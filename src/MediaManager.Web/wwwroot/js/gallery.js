// Galeri görüntüleyicisi (İB 8.4, P0 §6A). Sayfadaki <a data-mm-photo="{id}" href="api/photos/{id}/view"> bağlantılarını tam ekran
// görüntüleyicide (#mm-viewer, PhotoViewer.razor) sırayla gösterir: önceki/sonraki, klavye, dokunmatik kaydırma, yakınlaştırma,
// bilgi paneli (EXIF), slayt gösterisi, orijinali indirme. Olaylar document üzerinden dinlenir; Blazor'un gelişmiş gezinmesi
// işaretlemeyi değiştirse de bağlama gerekmez. CSP: stil yalnızca CSSOM ile, metin yalnızca textContent ile yazılır.
const slideshowMs = 5000;
const swipePx = 50;
const maxZoom = 5;
const zoomStep = 1.5;

const state = { items: [], index: 0, opener: null, zoom: 1, panX: 0, panY: 0, timer: 0, info: false, drag: null, cache: new Map() };

const viewer = () => document.getElementById('mm-viewer');
const part = name => viewer()?.querySelector(`[data-mm-${name}]`);
const isOpen = () => viewer() && !viewer().hidden;

function scopeOf(anchor) {
    // "Bu gün geçmişte" şeridi kendi içinde gezilir; ızgaradaki fotoğraflar şeridi atlar.
    const strip = anchor.closest('.mm-photo-strip');
    const all = Array.from((strip ?? document).querySelectorAll('a[data-mm-photo]'));
    return strip ? all : all.filter(a => !a.closest('.mm-photo-strip'));
}

function open(anchor) {
    const root = viewer();
    if (!root) {
        return false;
    }

    state.items = scopeOf(anchor);
    state.opener = anchor;
    root.hidden = false;
    document.body.classList.add('overflow-hidden');
    show(state.items.indexOf(anchor));
    root.querySelector('[data-mm-action="close"]')?.focus();
    return true;
}

function close() {
    const root = viewer();
    if (!root) {
        return;
    }

    stopSlideshow();
    root.hidden = true;
    part('image')?.removeAttribute('src');
    document.body.classList.remove('overflow-hidden');
    state.opener?.focus();
}

function show(index) {
    const count = state.items.length;
    if (count === 0) {
        return;
    }

    state.index = (index + count) % count;
    const anchor = state.items[state.index];
    const image = part('image');
    resetZoom();
    part('error').hidden = true;
    image.classList.add('is-loading');
    image.alt = anchor.getAttribute('aria-label') ?? '';
    image.src = anchor.href;
    part('title').textContent = anchor.getAttribute('aria-label') ?? '';
    part('count').textContent = `${state.index + 1} / ${count}`;
    part('download').removeAttribute('href');
    preload(state.index + 1);
    preload(state.index - 1);
    loadInfo(anchor.dataset.mmPhoto);
}

function preload(index) {
    const anchor = state.items[(index + state.items.length) % state.items.length];
    if (anchor) {
        new Image().src = anchor.href;
    }
}

async function loadInfo(id) {
    let info = state.cache.get(id);
    if (!info) {
        try {
            const response = await fetch(`api/photos/${id}/info`, { headers: { Accept: 'application/json' } });
            if (!response.ok) {
                return;
            }
            info = await response.json();
            state.cache.set(id, info);
        } catch {
            return;
        }
    }

    if (state.items[state.index]?.dataset.mmPhoto !== id) {
        return;
    }

    if (info.download) {
        part('download').href = info.download;
    }
    renderInfo(info);
}

function renderInfo(info) {
    const list = part('info-list');
    const labels = viewer().dataset;
    const rows = [
        [labels.lTaken, info.taken && (info.dateFromExif ? info.taken : `${info.taken} (${labels.lTakenFile})`)],
        [labels.lCamera, info.camera],
        [labels.lLens, info.lens],
        [labels.lExposure, info.exposure],
        [labels.lSize, info.size],
        [labels.lFormat, info.format],
        [labels.lFile, info.file],
        [labels.lAlbum, info.album],
    ];
    list.replaceChildren();
    for (const [label, value] of rows) {
        if (!value) {
            continue;
        }
        const dt = document.createElement('dt');
        dt.textContent = label;
        const dd = document.createElement('dd');
        dd.textContent = value;
        list.append(dt, dd);
    }
}

function toggleInfo(force) {
    state.info = force ?? !state.info;
    part('info').hidden = !state.info;
    viewer().querySelector('[data-mm-action="info"]')?.setAttribute('aria-pressed', String(state.info));
}

function applyZoom() {
    const image = part('image');
    image.style.setProperty('--mm-zoom', String(state.zoom));
    image.style.setProperty('--mm-pan-x', `${state.panX}px`);
    image.style.setProperty('--mm-pan-y', `${state.panY}px`);
    image.classList.toggle('is-zoomed', state.zoom > 1);
    viewer().querySelector('[data-mm-action="zoom"]')?.setAttribute('aria-pressed', String(state.zoom > 1));
}

function setZoom(zoom) {
    state.zoom = Math.min(maxZoom, Math.max(1, zoom));
    if (state.zoom === 1) {
        state.panX = 0;
        state.panY = 0;
    }
    applyZoom();
}

function resetZoom() {
    state.zoom = 1;
    state.panX = 0;
    state.panY = 0;
    if (part('image')) {
        applyZoom();
    }
}

function toggleSlideshow() {
    if (state.timer) {
        stopSlideshow();
        return;
    }

    state.timer = window.setInterval(() => show(state.index + 1), slideshowMs);
    setSlideshowButton(true);
}

function stopSlideshow() {
    window.clearInterval(state.timer);
    state.timer = 0;
    setSlideshowButton(false);
}

function setSlideshowButton(running) {
    const button = viewer()?.querySelector('[data-mm-action="slideshow"]');
    if (!button) {
        return;
    }
    button.setAttribute('aria-pressed', String(running));
    button.querySelector('i')?.classList.toggle('bi-pause-fill', running);
    button.querySelector('i')?.classList.toggle('bi-play-fill', !running);
}

const actions = {
    close,
    prev: () => show(state.index - 1),
    next: () => show(state.index + 1),
    info: () => toggleInfo(),
    slideshow: toggleSlideshow,
    zoom: () => setZoom(state.zoom > 1 ? 1 : 2.5),
};

document.addEventListener('click', event => {
    if (event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) {
        return;
    }

    const action = event.target.closest('#mm-viewer [data-mm-action]');
    if (action) {
        event.preventDefault();
        actions[action.dataset.mmAction]?.();
        return;
    }

    const anchor = event.target.closest('a[data-mm-photo]');
    if (anchor && open(anchor)) {
        event.preventDefault();
    }
});

document.addEventListener('keydown', event => {
    if (!isOpen()) {
        return;
    }

    const keys = {
        Escape: close,
        ArrowLeft: actions.prev,
        ArrowRight: actions.next,
        Home: () => show(0),
        End: () => show(state.items.length - 1),
        i: actions.info,
        I: actions.info,
        s: toggleSlideshow,
        S: toggleSlideshow,
        z: actions.zoom,
        Z: actions.zoom,
        '+': () => setZoom(state.zoom * zoomStep),
        '-': () => setZoom(state.zoom / zoomStep),
    };

    if (event.key === 'Tab') {
        // Odak görüntüleyicinin içinde kalır (aria-modal).
        const focusable = Array.from(viewer().querySelectorAll('button, a[href]')).filter(element => !element.closest('[hidden]'));
        const first = focusable[0];
        const last = focusable[focusable.length - 1];
        if (event.shiftKey && document.activeElement === first) {
            last.focus();
            event.preventDefault();
        } else if (!event.shiftKey && document.activeElement === last) {
            first.focus();
            event.preventDefault();
        }
        return;
    }

    const handler = keys[event.key];
    if (handler) {
        event.preventDefault();
        handler();
    }
});

document.addEventListener('load', event => {
    if (event.target.matches?.('#mm-viewer [data-mm-image]')) {
        event.target.classList.remove('is-loading');
    }
}, true);

document.addEventListener('error', event => {
    if (event.target.matches?.('#mm-viewer [data-mm-image]') && event.target.getAttribute('src')) {
        event.target.classList.remove('is-loading');
        part('error').hidden = false;
    }
}, true);

document.addEventListener('dblclick', event => {
    if (event.target.closest('#mm-viewer [data-mm-stage]')) {
        actions.zoom();
    }
});

document.addEventListener('wheel', event => {
    if (!event.target.closest('#mm-viewer [data-mm-stage]')) {
        return;
    }
    event.preventDefault();
    setZoom(event.deltaY < 0 ? state.zoom * 1.2 : state.zoom / 1.2);
}, { passive: false });

// Dokunmatik ve fare: yakınlaştırılmamışken yatay kaydırma önceki/sonraki, aşağı kaydırma kapatır; yakınlaştırılmışken sürükleme kaydırır.
document.addEventListener('pointerdown', event => {
    const stage = event.target.closest('#mm-viewer [data-mm-stage]');
    if (!stage || !event.isPrimary) {
        return;
    }
    state.drag = { x: event.clientX, y: event.clientY, panX: state.panX, panY: state.panY };
});

document.addEventListener('pointermove', event => {
    if (!state.drag || state.zoom === 1 || !isOpen()) {
        return;
    }
    state.panX = state.drag.panX + (event.clientX - state.drag.x);
    state.panY = state.drag.panY + (event.clientY - state.drag.y);
    applyZoom();
});

document.addEventListener('pointerup', event => {
    const drag = state.drag;
    state.drag = null;
    if (!drag || state.zoom > 1 || !isOpen()) {
        return;
    }

    const dx = event.clientX - drag.x;
    const dy = event.clientY - drag.y;
    if (Math.abs(dx) > swipePx && Math.abs(dx) > Math.abs(dy)) {
        show(state.index + (dx < 0 ? 1 : -1));
    } else if (dy > swipePx * 2 && Math.abs(dy) > Math.abs(dx)) {
        close();
    }
});

if (window.Blazor) {
    // Sayfa değişince açık görüntüleyici ve slayt gösterisi kapanır.
    window.Blazor.addEventListener('enhancedload', () => {
        stopSlideshow();
        state.items = [];
        document.body.classList.remove('overflow-hidden');
    });
}
