// Runs in <head> before the page paints: applies the saved theme choice (Light, Dark or Device) to <html> so the first
// paint already has the right background, on the interactive pages and the statically rendered sign-in pages alike.
// The choice lives in this browser's local storage only; the server never sees it.
(function () {
    var mode = 'device';
    try {
        var saved = window.localStorage.getItem('tj-theme');
        if (saved === 'light' || saved === 'dark' || saved === 'device') {
            mode = saved;
        }
    } catch (e) { /* storage blocked: follow the device */ }

    var dark = mode === 'dark' || (mode === 'device' && window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches);
    var root = document.documentElement;
    root.setAttribute('data-theme', dark ? 'dark' : 'light');
    root.setAttribute('data-theme-mode', mode);
    root.style.colorScheme = dark ? 'dark' : 'light';
    var meta = document.querySelector('meta[name="theme-color"]');
    if (meta) {
        meta.setAttribute('content', dark ? '#020617' : '#ffffff');
    }
})();
