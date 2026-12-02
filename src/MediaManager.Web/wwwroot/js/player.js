// Video oynatıcı (İB 7.1, P0 §7, D7): özel kontroller, klavye kısayolları, tam ekran, resim içinde resim, hız, bölümler ve
// hareketsizlikte gizlenen kontroller. İlerleme bildirimi (heartbeat) player-progress.js'tedir.
// JavaScript yoksa video tarayıcının kendi denetimleriyle oynar; bu dosya onları kaldırıp özel kontrolleri açar (.mm-enhanced).
// CSP style-src 'self': konumlar CSSOM ile (style.setProperty) yazılır.
const idleDelayMs = 3000;
const seekStepSeconds = 10;
const volumeStep = 0.05;
const heartbeatMs = 10000;
// Ses düzeyi ve son seçilen ses/altyazı dili (İB 7.6) bu tarayıcıda hatırlanır; altyazı dili "off" ise kapalı açılır.
const storage = { volume: 'mm-player-volume', muted: 'mm-player-muted', audioLanguage: 'mm-player-audio-lang', subtitleLanguage: 'mm-player-subtitle-lang' };
const bound = new WeakSet();

function clock(seconds) {
    if (!Number.isFinite(seconds) || seconds < 0) {
        seconds = 0;
    }

    const total = Math.floor(seconds);
    const h = Math.floor(total / 3600);
    const m = Math.floor((total % 3600) / 60);
    const s = String(total % 60).padStart(2, '0');
    return h > 0 ? `${h}:${String(m).padStart(2, '0')}:${s}` : `${m}:${s}`;
}

function percent(value, total) {
    return total > 0 ? `${Math.min(100, Math.max(0, (value / total) * 100))}%` : '0%';
}

// İstemci profili (İB 7.2, Architecture §6.7): tarayıcının <video> ile doğrudan oynatabildiği kapsayıcı ve codec'ler.
// Anahtarlar sunucudaki PlaybackCodecs ile aynıdır. Sonuç tarayıcı oturumu boyunca sessionStorage'da tutulur.
const profileKey = 'mm-client-profile-v1';
const containerTests = { mp4: 'video/mp4', webm: 'video/webm', matroska: 'video/x-matroska' };
const videoTests = {
    h264: 'video/mp4; codecs="avc1.640028"',
    'h264-10': 'video/mp4; codecs="avc1.6e0028"',
    hevc: 'video/mp4; codecs="hvc1.1.6.L120.90"',
    'hevc-10': 'video/mp4; codecs="hvc1.2.4.L120.90"',
    av1: 'video/mp4; codecs="av01.0.08M.08"',
    'av1-10': 'video/mp4; codecs="av01.0.08M.10"',
    vp9: 'video/webm; codecs="vp9"',
    'vp9-10': 'video/webm; codecs="vp09.02.40.10"'
};
const audioTests = {
    aac: 'audio/mp4; codecs="mp4a.40.2"',
    mp3: 'audio/mpeg',
    ac3: 'audio/mp4; codecs="ac-3"',
    eac3: 'audio/mp4; codecs="ec-3"',
    opus: 'audio/webm; codecs="opus"',
    flac: 'audio/mp4; codecs="flac"',
    vorbis: 'audio/webm; codecs="vorbis"'
};

function clientProfile(video) {
    try {
        const cached = sessionStorage.getItem(profileKey);
        if (cached) {
            return JSON.parse(cached);
        }
    } catch { /* Bozuk veya erişilemeyen depolama: yeniden ölçülür. */ }

    const supported = tests => Object.keys(tests).filter(key => video.canPlayType(tests[key]) !== '');
    const profile = {
        containers: supported(containerTests),
        video: supported(videoTests),
        audio: supported(audioTests),
        adaptiveStreaming: typeof window.MediaSource !== 'undefined' || video.canPlayType('application/vnd.apple.mpegurl') !== ''
    };
    try {
        sessionStorage.setItem(profileKey, JSON.stringify(profile));
    } catch { /* Depolama kapalı: her açılışta ölçülür. */ }

    return profile;
}

// Sunucu kararı (POST /api/playback/{itemId}/start). Hata olursa null: oynatıcı doğrudan dener.
async function decide(player, video, options) {
    try {
        const response = await fetch(`api/playback/${player.dataset.mmItemId}/start`, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', 'X-MM-Request': '1' },
            body: JSON.stringify({ fileId: video.dataset.mmFileId, ...clientProfile(video), ...options })
        });
        return response.ok ? await response.json() : null;
    } catch {
        return null;
    }
}

function bind(player) {
    if (bound.has(player)) {
        return;
    }

    bound.add(player);
    const video = player.querySelector('video');
    const seek = player.querySelector('[data-mm-seek]');
    const panel = player.querySelector('[data-mm-panel]');
    const volume = player.querySelector('[data-mm-volume]');
    const current = player.querySelector('[data-mm-current]');
    const duration = player.querySelector('[data-mm-duration]');
    const speedLabel = player.querySelector('[data-mm-speed-label]');
    const errorBox = player.querySelector('[data-mm-error]');
    const button = action => player.querySelector(`[data-mm-action="${action}"]`);
    const icon = (action, name) => {
        const element = button(action)?.querySelector('i');
        if (element) {
            element.className = `bi ${name}`;
        }
    };
    const label = (action, text) => button(action)?.setAttribute('aria-label', text);

    video.controls = false;
    player.classList.add('mm-enhanced');

    // Ses düzeyi tarayıcıda hatırlanır.
    const savedVolume = Number.parseFloat(localStorage.getItem(storage.volume) ?? '');
    if (Number.isFinite(savedVolume)) {
        video.volume = Math.min(1, Math.max(0, savedVolume));
    }
    video.muted = localStorage.getItem(storage.muted) === '1';


    // Altyazılar (İB 7.3): seçilen WebVTT <track> olarak eklenir; zaman kaydırma cue zamanlarını istemcide değiştirir (±10 sn).
    const subtitleButtons = Array.from(panel.querySelectorAll('[data-mm-subtitle]'));
    const subtitleTiming = panel.querySelector('[data-mm-subtitle-timing]');
    const subtitleOutput = panel.querySelector('[data-mm-subtitle-offset]');
    const originalCueTimes = new WeakMap();
    const maxSubtitleOffset = 10;
    const subtitleLine = -4;
    let subtitleOffset = 0;
    let activeSubtitle = '';
    let lastSubtitle = subtitleButtons.find(b => b.dataset.mmSubtitlePreferred) ?? subtitleButtons.find(b => b.dataset.mmSubtitle && !b.disabled);

    function shiftCues(track) {
        for (const cue of Array.from(track?.cues ?? [])) {
            let original = originalCueTimes.get(cue);
            if (!original) {
                original = { start: cue.startTime, end: cue.endTime };
                originalCueTimes.set(cue, original);
            }

            // HLS oturumu ortadan başladıysa cue zamanları oturum zamanına çevrilir.
            cue.startTime = Math.max(0, original.start + subtitleOffset - timeOffset);
            cue.endTime = Math.max(0, original.end + subtitleOffset - timeOffset);
            if (cue.line === 'auto') {
                // Alt kontrol çubuğunun üstünde kalsın (kendi konumu olan cue'lara dokunulmaz).
                cue.line = subtitleLine;
            }
        }
    }

    // Kullanıcının seçtiği altyazı dili hatırlanır (kapalı → "off"); dili bilinmeyen parça hatırlanmaz.
    function rememberSubtitle(choice) {
        const active = choice && (choice.dataset.mmSubtitle || choice.dataset.mmSubtitleBurn);
        if (!active) {
            localStorage.setItem(storage.subtitleLanguage, 'off');
        } else if (choice.dataset.mmSubtitleLang) {
            localStorage.setItem(storage.subtitleLanguage, choice.dataset.mmSubtitleLang);
        }
    }

    // Görüntü tabanlı altyazı (İB 7.5) <track> ile gösterilemez; seçilirse sunucu videoya gömer (yeni dönüştürme oturumu).
    function selectSubtitle(choice) {
        const url = choice?.dataset.mmSubtitle ?? '';
        const burn = choice?.dataset.mmSubtitleBurn ?? '';
        activeSubtitle = url || (burn ? `burn:${burn}` : '');
        video.querySelectorAll('track').forEach(track => track.remove());
        subtitleButtons.forEach(option => {
            const selected = choice ? option === choice : option.dataset.mmSubtitle === '' && !option.dataset.mmSubtitleBurn;
            option.classList.toggle('selected', selected);
            option.setAttribute('aria-pressed', selected ? 'true' : 'false');
        });
        subtitleTiming?.classList.toggle('d-none', !url);
        subtitleTiming?.classList.toggle('d-flex', !!url);
        button('subtitles')?.setAttribute('aria-pressed', activeSubtitle ? 'true' : 'false');
        button('subtitles')?.classList.toggle('active', !!activeSubtitle);
        if (burn !== burnIn) {
            burnIn = burn;
            restartAt(position());
        }

        if (activeSubtitle) {
            lastSubtitle = choice;
        }

        if (!url) {
            return;
        }

        const track = document.createElement('track');
        track.kind = 'subtitles';
        track.label = choice.dataset.mmSubtitleLabel ?? '';
        track.src = url;
        track.default = true;
        track.addEventListener('load', () => {
            track.track.mode = 'showing';
            shiftCues(track.track);
        });
        video.appendChild(track);
        track.track.mode = 'showing';
    }

    function toggleSubtitles() {
        selectSubtitle(activeSubtitle ? null : lastSubtitle);
    }

    function setSubtitleOffset(delta) {
        subtitleOffset = delta === 0 ? 0 : Math.min(maxSubtitleOffset, Math.max(-maxSubtitleOffset, subtitleOffset + delta));
        const lang = document.documentElement.lang || undefined;
        subtitleOutput.textContent = subtitleOutput.dataset.mmFormat.replace('{0}', subtitleOffset.toLocaleString(lang, { signDisplay: 'exceptZero' }));
        Array.from(video.textTracks).forEach(shiftCues);
    }
    let blocked = false;

    function hideError() {
        blocked = false;
        errorBox.classList.add('d-none');
        player.classList.remove('mm-failed');
    }

    function showError(text, reasons) {
        errorBox.querySelector('[data-mm-error-text]').textContent = text;
        const list = errorBox.querySelector('[data-mm-reasons]');
        list.replaceChildren(...reasons.map(reason => {
            const item = document.createElement('li');
            item.textContent = reason.text;
            return item;
        }));
        errorBox.classList.remove('d-none');
        player.classList.add('mm-failed');
    }

    // Zaman çizelgesi (İB 7.4): HLS oturumu dosyanın ortasından başlayabilir; video.currentTime oturumun başından sayılır, ekrandaki
    // konum = timeOffset + currentTime. Toplam süre sunucunun bildirdiği süredir (canlı HLS listesinde video.duration sonsuzdur).
    let timeOffset = 0;
    let hls = null;
    let sessionId = null;
    let sessionLost = false;
    let restarting = false;
    let quality = '';
    let burnIn = '';
    let audioIndex = '';
    const audioButtons = Array.from(panel.querySelectorAll('[data-mm-audio]'));

    function markAudio(choice) {
        audioButtons.forEach(option => {
            const selected = option === choice;
            option.classList.toggle('selected', selected);
            option.setAttribute('aria-pressed', selected ? 'true' : 'false');
        });
    }

    // Ses parçası (İB 7.6): sunucu yeniden karar verir; varsayılan dışındaki parça kapsayıcı değişimiyle (DirectStream) çalınır.
    function selectAudio(choice) {
        audioIndex = choice.dataset.mmAudio;
        markAudio(choice);
        if (choice.dataset.mmAudioLang) {
            localStorage.setItem(storage.audioLanguage, choice.dataset.mmAudioLang);
        }

        restartAt(position());
    }
    const knownDuration = Number.parseFloat(player.dataset.mmTotal ?? '');

    const total = () => (Number.isFinite(knownDuration) && knownDuration > 0 ? knownDuration : Number.isFinite(video.duration) ? video.duration : 0);
    const position = () => timeOffset + (Number.isFinite(video.currentTime) ? video.currentTime : 0);

    // HLS'de üretilmiş aralığın sonu (oturum zamanıyla); DirectPlay'de toplam süre.
    function availableEnd() {
        if (!hls) {
            return total();
        }

        const ranges = video.seekable;
        return ranges.length > 0 ? ranges.end(ranges.length - 1) : 0;
    }

    function seekTo(seconds) {
        if (total() <= 0) {
            return;
        }

        const target = Math.min(total(), Math.max(0, seconds));
        const local = target - timeOffset;
        if (local >= 0 && local <= availableEnd()) {
            video.currentTime = local;
        } else {
            restartAt(target);
        }
    }

    function renderTime() {
        const now = position();
        seek.style.setProperty('--mm-progress', percent(now, total()));
        seek.setAttribute('aria-valuemax', String(Math.floor(total())));
        seek.setAttribute('aria-valuenow', String(Math.floor(now)));
        seek.setAttribute('aria-valuetext', `${clock(now)} / ${clock(total())}`);
        current.textContent = clock(now);
    }

    function renderBuffered() {
        const ranges = video.buffered;
        const end = ranges.length > 0 ? ranges.end(ranges.length - 1) : 0;
        seek.style.setProperty('--mm-buffered', percent(timeOffset + end, total()));
    }

    function renderDuration() {
        duration.textContent = clock(total());
        player.querySelectorAll('[data-mm-chapter-at]').forEach(marker =>
            marker.style.setProperty('--mm-chapter', percent(Number.parseFloat(marker.dataset.mmChapterAt), total())));
        renderTime();
    }

    function setTimeOffset(seconds) {
        timeOffset = seconds;
        video.dataset.mmTimeOffset = String(seconds);
        Array.from(video.textTracks).forEach(shiftCues);
    }

    // HLS kaynağını bağlar (hls.js; tarayıcı HLS'yi kendisi oynatıyor ve MediaSource yoksa doğrudan).
    async function attachHls(url) {
        hls?.destroy();
        hls = null;
        // Doğrudan akış adresi bırakılmaz; tarayıcı dosyayı kısmen (ör. sessiz) oynatmasın.
        video.removeAttribute('src');
        video.load();
        if (video.canPlayType('application/vnd.apple.mpegurl') !== '' && typeof window.MediaSource === 'undefined') {
            video.src = url;
            return;
        }

        const { default: Hls } = await import(new URL(player.dataset.mmHls, document.baseURI).href);
        hls = new Hls({ enableWorker: false, startPosition: 0, backBufferLength: 90, manifestLoadingMaxRetry: 6 });
        let mediaRecoveries = 0;
        hls.on(Hls.Events.ERROR, (_, data) => {
            if (!data.fatal) {
                return;
            }

            if (data.type === Hls.ErrorTypes.MEDIA_ERROR && mediaRecoveries++ < 2) {
                hls.recoverMediaError();
            } else if (data.type === Hls.ErrorTypes.NETWORK_ERROR && !restarting) {
                // Oturum zaman aşımıyla kapanmış olabilir: kaldığı yerden yeni oturum.
                restartAt(position());
            } else {
                showError(errorBox.dataset.mmTextConvert, []);
            }
        });
        hls.loadSource(url);
        hls.attachMedia(video);
    }

    // Karar ve (gerekirse) yeni HLS oturumu; sarma üretilmiş aralığın dışındaysa veya oturum kaybolduysa çağrılır.
    async function restartAt(seconds) {
        if (restarting) {
            return;
        }

        restarting = true;
        const wasPlaying = !video.paused;
        try {
            const result = await decide(player, video, { startSeconds: seconds, replacesSessionId: sessionId, ...choices() });
            await apply(result, wasPlaying, seconds);
        } finally {
            restarting = false;
        }
    }

    // Seçilen kalite (kbps) ve videoya gömülecek altyazı; her kararda sunucuya gider.
    const choices = () => ({
        maxBitrateKbps: quality ? Number.parseInt(quality, 10) : null,
        subtitleStreamIndex: burnIn ? Number.parseInt(burnIn, 10) : null,
        audioStreamIndex: audioIndex ? Number.parseInt(audioIndex, 10) : null
    });

    function stopSession() {
        if (sessionId) {
            fetch(`api/hls/${sessionId}/stop`, { method: 'POST', headers: { 'X-MM-Request': '1' } }).catch(() => { });
            sessionId = null;
        }
    }

    // Sunucu kararını uygular: DirectPlay dosyanın kendisi, DirectStream ve Transcode HLS oturumu, diğerleri hata ve gerekçeler.
    // at: oynatıcının o anki konumu (kalite değişiminde HLS'den doğrudan oynatmaya dönerken kaldığı yer).
    async function apply(result, play, at = 0) {
        if (!result || result.method === 'DirectPlay') {
            if (hls || (result && !video.getAttribute('src'))) {
                // HLS'den doğrudan oynatmaya dönüş (ör. kalite "Otomatik"e alındı).
                hls?.destroy();
                hls = null;
                stopSession();
                setTimeOffset(0);
                video.src = result.streamUrl;
                video.addEventListener('loadedmetadata', () => { video.currentTime = at; }, { once: true });
            }

            hideError();
            if (play) {
                video.play().catch(() => { });
            }

            return;
        }

        if ((result.method !== 'DirectStream' && result.method !== 'Transcode') || !result.streamUrl) {
            blocked = true;
            video.pause();
            video.removeAttribute('src');
            video.load();
            const text = result.error ?? (result.method === 'Unavailable' ? errorBox.dataset.mmTextUnavailable : errorBox.dataset.mmTextConvert);
            showError(text, result.error ? [] : result.reasons);
            return;
        }

        hideError();
        sessionId = result.sessionId;
        sessionLost = false;
        video.dataset.mmResume = '0';
        setTimeOffset(result.startSeconds ?? 0);
        await attachHls(result.streamUrl);
        renderDuration();
        if (play) {
            video.play().catch(() => { });
        }
    }

    // Heartbeat (ADR-0019): oturum açıkken 10 sn'de bir; sayfa kapanınca oturum hemen kapatılır.
    const heartbeat = setInterval(() => {
        if (!player.isConnected) {
            clearInterval(heartbeat);
            return;
        }

        if (sessionId) {
            fetch(`api/hls/${sessionId}/ping`, { method: 'POST', headers: { 'X-MM-Request': '1' } })
                .then(response => { sessionLost = response.status === 404; })
                .catch(() => { });
        }
    }, heartbeatMs);
    window.addEventListener('pagehide', () => {
        if (sessionId) {
            fetch(`api/hls/${sessionId}/stop`, { method: 'POST', keepalive: true, headers: { 'X-MM-Request': '1' } }).catch(() => { });
        }
    });

    function renderPlay() {
        icon('play', video.paused ? 'bi-play-fill' : 'bi-pause-fill');
        label('play', video.paused ? button('play').dataset.mmLabelPlay : button('play').dataset.mmLabelPause);
        player.classList.toggle('mm-paused', video.paused);
        wake();
    }

    function renderVolume() {
        const silent = video.muted || video.volume === 0;
        icon('mute', silent ? 'bi-volume-mute-fill' : video.volume < 0.5 ? 'bi-volume-down-fill' : 'bi-volume-up-fill');
        label('mute', silent ? button('mute').dataset.mmLabelUnmute : button('mute').dataset.mmLabelMute);
        volume.value = String(video.muted ? 0 : video.volume);
        localStorage.setItem(storage.volume, String(video.volume));
        localStorage.setItem(storage.muted, video.muted ? '1' : '0');
    }

    function renderFullscreen() {
        const active = document.fullscreenElement === player;
        icon('fullscreen', active ? 'bi-fullscreen-exit' : 'bi-fullscreen');
        label('fullscreen', active ? button('fullscreen').dataset.mmLabelExit : button('fullscreen').dataset.mmLabelEnter);
    }

    function togglePlay() {
        if (blocked) {
            return;
        }

        if (video.paused && sessionLost) {
            restartAt(position()).then(() => video.play().catch(() => { }));
        } else if (video.paused) {
            video.play().catch(() => { /* Desteklenmeyen biçim "error" olayında gösterilir. */ });
        } else {
            video.pause();
        }
    }

    function setVolume(value) {
        video.volume = Math.min(1, Math.max(0, value));
        video.muted = video.volume === 0;
    }

    function toggleFullscreen() {
        if (document.fullscreenElement) {
            document.exitFullscreen().catch(() => { });
        } else {
            player.requestFullscreen?.().catch(() => { });
        }
    }

    function togglePanel(open) {
        const show = open ?? panel.classList.contains('d-none');
        panel.classList.toggle('d-none', !show);
        button('panel').setAttribute('aria-expanded', show ? 'true' : 'false');
        if (show) {
            panel.querySelector('.selected, button')?.focus();
        }
    }

    function setSpeed(rate) {
        video.playbackRate = rate;
        panel.querySelectorAll('[data-mm-speed]').forEach(option => {
            const selected = Number.parseFloat(option.dataset.mmSpeed) === rate;
            option.classList.toggle('selected', selected);
            option.setAttribute('aria-pressed', selected ? 'true' : 'false');
        });
        speedLabel.textContent = `${rate.toLocaleString(document.documentElement.lang || undefined)}×`;
    }

    // Kontroller hareketsizlikte gizlenir; duraklatılmışken veya panel açıkken görünür kalır.
    let idleTimer = 0;
    function wake() {
        player.classList.remove('mm-idle');
        clearTimeout(idleTimer);
        idleTimer = setTimeout(() => {
            if (!video.paused && panel.classList.contains('d-none')) {
                player.classList.add('mm-idle');
            }
        }, idleDelayMs);
    }

    // Konum çubuğu: işaretçiyle sürükleme.
    function seekFromPointer(event) {
        const rect = seek.getBoundingClientRect();
        seekTo(((event.clientX - rect.left) / rect.width) * total());
    }

    seek.addEventListener('pointerdown', event => {
        seek.setPointerCapture(event.pointerId);
        seekFromPointer(event);
    });
    seek.addEventListener('pointermove', event => {
        if (seek.hasPointerCapture(event.pointerId)) {
            seekFromPointer(event);
        }
    });
    seek.addEventListener('keydown', event => {
        if (event.key === 'Home' || event.key === 'End') {
            event.preventDefault();
            seekTo(event.key === 'Home' ? 0 : total());
        }
    });

    player.addEventListener('click', event => {
        const target = event.target.closest('[data-mm-action], [data-mm-speed], [data-mm-seek-to], [data-mm-subtitle], [data-mm-subtitle-shift], [data-mm-quality], [data-mm-audio]');
        if (!target) {
            if (event.target === video) {
                togglePlay();
            }

            return;
        }

        if (target.dataset.mmAudio !== undefined) {
            selectAudio(target);
            return;
        }

        if (target.dataset.mmSubtitle !== undefined) {
            selectSubtitle(target);
            rememberSubtitle(target);
            return;
        }

        if (target.dataset.mmSubtitleShift !== undefined) {
            setSubtitleOffset(Number.parseFloat(target.dataset.mmSubtitleShift));
            return;
        }

        if (target.dataset.mmQuality !== undefined) {
            // Kalite (İB 7.5): sunucu yeniden karar verir; gerekirse dönüştürme oturumu kaldığı yerden açılır.
            quality = target.dataset.mmQuality;
            panel.querySelectorAll('[data-mm-quality]').forEach(option => {
                const selected = option === target;
                option.classList.toggle('selected', selected);
                option.setAttribute('aria-pressed', selected ? 'true' : 'false');
            });
            restartAt(position());
            return;
        }

        if (target.dataset.mmSpeed) {
            setSpeed(Number.parseFloat(target.dataset.mmSpeed));
            return;
        }

        if (target.dataset.mmSeekTo) {
            seekTo(Number.parseFloat(target.dataset.mmSeekTo));
            return;
        }

        switch (target.dataset.mmAction) {
            case 'play': togglePlay(); break;
            case 'back': seekTo(position() - seekStepSeconds); break;
            case 'forward': seekTo(position() + seekStepSeconds); break;
            case 'mute': video.muted = !video.muted; break;
            case 'fullscreen': toggleFullscreen(); break;
            case 'panel': togglePanel(); break;
            case 'subtitles': toggleSubtitles(); rememberSubtitle(activeSubtitle ? lastSubtitle : null); break;
            case 'pip':
                (document.pictureInPictureElement ? document.exitPictureInPicture() : video.requestPictureInPicture()).catch(() => { });
                break;
        }
    });
    video.addEventListener('dblclick', toggleFullscreen);
    volume.addEventListener('input', () => setVolume(Number.parseFloat(volume.value)));

    // Klavye (Architecture §8.5): Space/K oynat-duraklat, ←/→ 10 sn, ↑/↓ ses, F tam ekran, M sessiz, Esc paneli kapatır.
    // Odak bir düğme, form alanı veya panelde ise o öğenin kendi tuşları geçerlidir.
    document.addEventListener('keydown', event => {
        if (!player.isConnected || event.ctrlKey || event.altKey || event.metaKey) {
            return;
        }

        const target = event.target;
        const inControl = target instanceof HTMLInputElement || target instanceof HTMLSelectElement || target instanceof HTMLTextAreaElement;
        const onButton = target instanceof HTMLButtonElement || target instanceof HTMLAnchorElement;
        wake();
        switch (event.key) {
            case ' ':
            case 'k':
            case 'K':
                if (onButton || inControl) {
                    return;
                }

                togglePlay();
                break;
            case 'ArrowLeft':
            case 'ArrowRight':
                if (inControl) {
                    return;
                }

                seekTo(position() + (event.key === 'ArrowLeft' ? -seekStepSeconds : seekStepSeconds));
                break;
            case 'ArrowUp':
            case 'ArrowDown':
                if (inControl) {
                    return;
                }

                setVolume(video.volume + (event.key === 'ArrowUp' ? volumeStep : -volumeStep));
                break;
            case 'c':
            case 'C':
                toggleSubtitles();
                rememberSubtitle(activeSubtitle ? lastSubtitle : null);
                break;
            case 'f':
            case 'F':
                toggleFullscreen();
                break;
            case 'm':
            case 'M':
                video.muted = !video.muted;
                break;
            case 'Escape':
                if (!panel.classList.contains('d-none')) {
                    togglePanel(false);
                    button('panel').focus();
                }

                return;
            default:
                return;
        }

        event.preventDefault();
    });

    ['pointermove', 'pointerdown', 'focusin'].forEach(name => player.addEventListener(name, wake));
    video.addEventListener('timeupdate', renderTime);
    video.addEventListener('progress', renderBuffered);
    video.addEventListener('durationchange', renderDuration);
    video.addEventListener('loadedmetadata', renderDuration);
    video.addEventListener('play', renderPlay);
    video.addEventListener('pause', renderPlay);
    video.addEventListener('volumechange', renderVolume);
    video.addEventListener('error', () => {
        if (!blocked) {
            showError(errorBox.dataset.mmTextConvert, []);
        }
    });
    document.addEventListener('fullscreenchange', renderFullscreen);

    if (document.pictureInPictureEnabled && !video.disablePictureInPicture) {
        button('pip').classList.remove('d-none');
    }

    // Atlanabilir bölümler ve sıradaki bölüm (İB 7.7).
    const skipButton = player.querySelector('[data-mm-skip]');
    const nextCard = player.querySelector('[data-mm-next]');
    const countdown = nextCard?.querySelector('[data-mm-countdown]');
    const segments = Array.from(player.querySelectorAll('[data-mm-segment]')).map(element => ({
        type: element.dataset.mmSegment,
        start: Number.parseFloat(element.dataset.mmStart),
        end: Number.parseFloat(element.dataset.mmEnd)
    }));
    const countdownSeconds = 10;
    let nextTimer = 0;
    let nextCancelled = false;

    function segmentAt(seconds) {
        return segments.find(segment => seconds >= segment.start && seconds < segment.end - 0.5);
    }

    function showNext() {
        // Ayarlar paneli açıkken (ör. düzenleyici outro işaretliyor) kart açılmaz; bölüm bittiyse yine de açılır.
        const panelOpen = !panel.classList.contains('d-none');
        if (!nextCard || nextCancelled || !nextCard.classList.contains('d-none') || (panelOpen && !video.ended)) {
            return;
        }

        nextCard.classList.remove('d-none');
        let left = countdownSeconds;
        const tick = () => {
            countdown.textContent = countdown.dataset.mmFormat.replace('{0}', String(left));
            if (left-- <= 0) {
                clearInterval(nextTimer);
                window.location.href = new URL(nextCard.dataset.mmNextUrl, document.baseURI).href;
            }
        };
        tick();
        nextTimer = setInterval(tick, 1000);
    }

    function cancelNext() {
        nextCancelled = true;
        clearInterval(nextTimer);
        nextCard?.classList.add('d-none');
    }

    function renderSegments() {
        const now = position();
        const segment = segmentAt(now);
        const outro = segments.find(item => item.type === 'outro');
        if (nextCard && !nextCard.classList.contains('d-none') && outro && now < outro.start) {
            // Outro'dan geri sarıldı: kart kapanır, geri sayım durur (iptal sayılmaz, outro'ya gelince yeniden açılır).
            clearInterval(nextTimer);
            nextCard.classList.add('d-none');
        }

        // Bölümde outro başlayınca sıradaki bölüm kartı açılır; diğer durumlarda "Atla" düğmesi.
        if (segment?.type === 'outro' && nextCard) {
            showNext();
            skipButton.classList.add('d-none');
            return;
        }

        if (!segment) {
            skipButton.classList.add('d-none');
            return;
        }

        skipButton.textContent = skipButton.dataset[`mmLabel${segment.type[0].toUpperCase()}${segment.type.slice(1)}`];
        skipButton.dataset.mmSkipTo = String(segment.end);
        skipButton.classList.remove('d-none');
    }

    skipButton.addEventListener('click', () => seekTo(Number.parseFloat(skipButton.dataset.mmSkipTo)));
    nextCard?.querySelector('[data-mm-next-cancel]')?.addEventListener('click', cancelNext);
    video.addEventListener('timeupdate', renderSegments);
    video.addEventListener('ended', showNext);

    // İşaretleme (düzenleyiciler): başlangıç/bitiş o anki konuma ayarlanır; kaydedince oynatıcıdaki bölüm listesi de güncellenir.
    const markStatus = panel.querySelector('[data-mm-mark-status]');
    const marks = {};
    panel.querySelectorAll('[data-mm-mark-type]').forEach(row => {
        const type = row.dataset.mmMarkType;
        const known = segments.find(segment => segment.type === type);
        marks[type] = { start: known?.start ?? null, end: known?.end ?? null };
        const range = row.querySelector('[data-mm-mark-range]');
        const show = () => {
            const mark = marks[type];
            range.textContent = mark.start === null && mark.end === null ? '' : `${mark.start === null ? '…' : clock(mark.start)} – ${mark.end === null ? '…' : clock(mark.end)}`;
        };
        show();
        row.addEventListener('click', async event => {
            const action = event.target.closest('[data-mm-mark]')?.dataset.mmMark;
            const fileId = video.dataset.mmFileId;
            if (action === 'start' || action === 'end') {
                marks[type][action] = Math.round(position() * 10) / 10;
                show();
                return;
            }

            if (action !== 'save' && action !== 'clear') {
                return;
            }

            const mark = marks[type];
            const body = action === 'save'
                ? JSON.stringify({ startSeconds: mark.start ?? 0, endSeconds: mark.end ?? total(), applyToSeason: !!panel.querySelector('[data-mm-mark-season]')?.checked })
                : null;
            const response = await fetch(`api/segments/${fileId}/${type}${action === 'clear' ? '/clear' : ''}`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json', 'X-MM-Request': '1' },
                body
            }).catch(() => null);
            if (!response?.ok) {
                markStatus.textContent = markStatus.dataset.mmFailed;
                return;
            }

            const result = await response.json();
            const index = segments.findIndex(segment => segment.type === type);
            if (index >= 0) {
                segments.splice(index, 1);
            }

            if (action === 'save') {
                segments.push({ type, start: mark.start ?? 0, end: mark.end ?? total() });
            } else {
                marks[type] = { start: null, end: null };
                show();
            }

            markStatus.textContent = markStatus.dataset.mmSaved.replace('{0}', String(result.affected));
        });
    });

    // Son seçimler (İB 7.6): hatırlanan dildeki ses parçası ve altyazı; yoksa varsayılan kurallar.
    const rememberedAudio = localStorage.getItem(storage.audioLanguage);
    const audioChoice = rememberedAudio ? audioButtons.find(b => b.dataset.mmAudioLang === rememberedAudio) : null;
    if (audioChoice && !audioChoice.dataset.mmAudioDefault) {
        audioIndex = audioChoice.dataset.mmAudio;
        markAudio(audioChoice);
    }

    const rememberedSubtitle = localStorage.getItem(storage.subtitleLanguage);
    const subtitleChoice = rememberedSubtitle && rememberedSubtitle !== 'off'
        ? subtitleButtons.find(b => b.dataset.mmSubtitle && b.dataset.mmSubtitleLang === rememberedSubtitle)
        : null;
    if (subtitleChoice) {
        selectSubtitle(subtitleChoice);
    } else if (rememberedSubtitle === 'off' && subtitleButtons.length > 0) {
        // Kullanıcı altyazıyı kapalı izlemeyi seçmişti; zorunlu parça da açılmaz, "Kapalı" seçili görünür.
        selectSubtitle(null);
    } else if (lastSubtitle?.dataset.mmSubtitlePreferred) {
        selectSubtitle(lastSubtitle);
    }

    renderPlay();
    renderVolume();
    renderDuration();
    player.focus({ preventScroll: true });

    // Önce sunucu karar verir (İB 7.2); doğrudan oynatılabiliyorsa oynatıcı "Oynat" ile açıldığı için otomatik başlar
    // (tarayıcı izin vermezse oynat düğmesi bekler). Karar alınamazsa (ağ hatası) doğrudan denenir.
    decide(player, video, { startSeconds: Number.parseFloat(video.dataset.mmResume || '0'), ...choices() }).then(result => apply(result, true));
}

function bindAll() {
    document.querySelectorAll('[data-mm-player]').forEach(bind);
}

bindAll();
if (window.Blazor) {
    window.Blazor.addEventListener('enhancedload', bindAll);
}
