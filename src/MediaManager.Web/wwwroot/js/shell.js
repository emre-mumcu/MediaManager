// Uygulama kabuğu (İB 4.2): masaüstü menüsünü daraltma ve genişletme.
// Durum çereze yazılır; sunucu sonraki sayfalarda aynı durumu ilk çizimde verir (menü zıplamaz).
// Çerez adı, değeri ve erişilebilir etiketler sunucudan data-* öznitelikleriyle gelir.
// Olay belgeye bağlanır; Blazor enhanced navigation DOM'u yenilese de çalışır.

const toggleSelector = "[data-mm-sidebar-toggle]";
const cookieMaxAgeSeconds = 60 * 60 * 24 * 365;

document.addEventListener("click", (event) => {
    const toggle = event.target instanceof Element ? event.target.closest(toggleSelector) : null;
    const shell = toggle?.closest(".mm-shell");
    if (!toggle || !shell) {
        return;
    }

    const collapsed = shell.classList.toggle("is-collapsed");
    toggle.setAttribute("aria-expanded", String(!collapsed));

    const label = collapsed ? toggle.dataset.mmLabelExpand : toggle.dataset.mmLabelCollapse;
    if (label) {
        toggle.setAttribute("aria-label", label);
        toggle.title = label;
    }

    const name = toggle.dataset.mmCookie;
    if (name) {
        const value = collapsed ? toggle.dataset.mmCookieValue : "";
        const maxAge = collapsed ? cookieMaxAgeSeconds : 0;
        document.cookie = `${name}=${value}; path=/; max-age=${maxAge}; samesite=lax`;
    }
});
