// Yalnızca maket: ?theme=light ile açık temayı göstermek için. Uygulamadaki tema geçişi İB 4.3'te.
const theme = new URLSearchParams(location.search).get('theme');
if (theme === 'light' || theme === 'dark') {
  document.documentElement.setAttribute('data-bs-theme', theme);
}
