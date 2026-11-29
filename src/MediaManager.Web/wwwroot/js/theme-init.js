// Sistem teması (İB 4.3, ADR-0030). <head> içinde eşzamanlı yüklenir; ilk boyamadan önce çalışır.
// Koyu ve açık tema sunucuda çizildiği için yalnızca data-mm-theme="system" iken iş yapar:
// işletim sisteminin tercihine göre data-bs-theme'i ayarlar ve tercih değişirse günceller.
// Blazor enhanced navigation <html> özniteliklerini sunucudaki değere döndürürse de yeniden uygular.
(function () {
    "use strict";

    var root = document.documentElement;
    if (root.getAttribute("data-mm-theme") !== "system" || !window.matchMedia) {
        return;
    }

    var prefersLight = window.matchMedia("(prefers-color-scheme: light)");

    function apply() {
        if (root.getAttribute("data-mm-theme") !== "system") {
            return;
        }

        var theme = prefersLight.matches ? "light" : "dark";
        if (root.getAttribute("data-bs-theme") !== theme) {
            root.setAttribute("data-bs-theme", theme);
        }
    }

    apply();
    prefersLight.addEventListener("change", apply);
    new MutationObserver(apply).observe(root, { attributes: true, attributeFilter: ["data-bs-theme", "data-mm-theme"] });
})();
