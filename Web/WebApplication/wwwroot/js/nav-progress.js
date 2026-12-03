// Shows the progress bar when a menu link (sidebar or mobile bottom bar) starts loading another page.
(function () {
    'use strict';

    var bar = document.getElementById('nb-progress');
    if (!bar) return;

    function show() { bar.classList.add('is-on'); }
    function hide() { bar.classList.remove('is-on'); }

    document.addEventListener('click', function (event) {
        var link = event.target.closest && event.target.closest('.nb-nav a, .nb-bottom-nav a');
        if (!link || event.defaultPrevented || event.button !== 0) return;
        if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
        if (link.target && link.target !== '_self') return;
        if (link.hasAttribute('download')) return;

        var href = link.getAttribute('href');
        if (!href || href.charAt(0) === '#') return;

        var url;
        try { url = new URL(link.href, window.location.href); } catch (e) { return; }
        if (url.origin !== window.location.origin) return;
        if (url.pathname === window.location.pathname && url.search === window.location.search && url.hash) return;

        show();
    });

    // Hide the bar when the browser restores this page from its back/forward cache.
    window.addEventListener('pageshow', hide);
})();
