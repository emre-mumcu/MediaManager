// Elle kare seçimi (İB 6.6b): kaydırıcı hareket edince önizleme karesi sunucudan istenir (kısa gecikmeyle).
// Sayfadaki <input type="range" data-mm-frame-slider data-mm-preview="img-id" data-mm-preview-url="api/img/{id}/preview">
// öğesine bağlanır. JavaScript yoksa sayfa "Önizle" düğmesiyle (GET ?t=) aynı işi yapar.
const delayMs = 250;
const bound = new WeakSet();

function bind(slider) {
    if (bound.has(slider)) {
        return;
    }

    bound.add(slider);
    const preview = document.getElementById(slider.dataset.mmPreview);
    const output = document.getElementById(slider.dataset.mmOutput);
    let timer = 0;
    slider.addEventListener('input', () => {
        if (output) {
            output.value = slider.value;
        }
        document.querySelectorAll('input[data-mm-frame-value]').forEach(input => { input.value = slider.value; });

        window.clearTimeout(timer);
        timer = window.setTimeout(() => {
            if (preview) {
                preview.src = `${slider.dataset.mmPreviewUrl}?t=${encodeURIComponent(slider.value)}`;
            }
        }, delayMs);
    });
}

function bindAll() {
    document.querySelectorAll('input[data-mm-frame-slider]').forEach(bind);
}

bindAll();
if (window.Blazor) {
    window.Blazor.addEventListener('enhancedload', bindAll);
}
