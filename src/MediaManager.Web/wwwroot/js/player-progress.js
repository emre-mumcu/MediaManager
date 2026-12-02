// İzleme ilerlemesi (İB 3.5): kaldığı yerden başlatır ve konumu /api/progress'e bildirir.
// Sayfadaki <video data-mm-file-id="..." data-mm-resume="saniye"> öğelerine bağlanır.
// Blazor enhanced navigation sayfayı yeniden yüklemeden değiştirdiği için 'enhancedload' olayında yeniden bağlanır.
const reportIntervalMs = 10000;
const bound = new WeakSet();

function report(video, keepalive) {
    const fileId = video.dataset.mmFileId;
    if (!fileId || !Number.isFinite(video.currentTime)) {
        return;
    }

    // HLS oturumu dosyanın ortasından başladıysa (İB 7.4) gerçek konum = başlangıç + oturum zamanı.
    const position = Number.parseFloat(video.dataset.mmTimeOffset || '0') + video.currentTime;

    fetch('api/progress', {
        method: 'POST',
        keepalive: keepalive,
        headers: { 'Content-Type': 'application/json', 'X-MM-Request': '1' },
        body: JSON.stringify({ fileId: fileId, positionSeconds: position })
    }).catch(() => { /* Bağlantı hatası oynatmayı etkilemez; sonraki raporda yeniden denenir. */ });
}

function bind(video) {
    if (bound.has(video)) {
        return;
    }

    bound.add(video);
    let lastReport = 0;

    video.addEventListener('loadedmetadata', () => {
        const resume = Number.parseFloat(video.dataset.mmResume || '0');
        if (resume > 0 && resume < video.duration) {
            video.currentTime = resume;
        }
    }, { once: true });

    video.addEventListener('timeupdate', () => {
        const now = Date.now();
        if (!video.paused && now - lastReport >= reportIntervalMs) {
            lastReport = now;
            report(video, false);
        }
    });

    video.addEventListener('pause', () => report(video, false));
    video.addEventListener('ended', () => report(video, false));
}

function bindAll() {
    document.querySelectorAll('video[data-mm-file-id]').forEach(bind);
}

// Sayfadan ayrılırken (sekme kapatma, başka sayfaya geçiş) son konum bildirilir.
window.addEventListener('pagehide', () => {
    document.querySelectorAll('video[data-mm-file-id]').forEach(video => {
        if (video.currentTime > 0) {
            report(video, true);
        }
    });
});

bindAll();
if (window.Blazor) {
    window.Blazor.addEventListener('enhancedload', bindAll);
}
