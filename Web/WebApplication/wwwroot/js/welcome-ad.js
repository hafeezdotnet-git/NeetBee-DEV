// Dashboard interstitial ad: shown once per browser session, 2 seconds after the dashboard loads.
// Close (×), "Maybe Later", a click outside the card or Escape hides it.
(function () {
    var ad = document.getElementById("nbw-ad");
    if (!ad) return;
    var KEY = "neetbee-dashboard-ad-shown";
    try { if (sessionStorage.getItem(KEY)) return; } catch (e) { /* storage blocked: still show it */ }

    // The dashboard content is zoomed on desktop; move the overlay to <body> so it covers the real screen at normal size.
    if (ad.parentElement !== document.body) document.body.appendChild(ad);

    var lastFocus = null;

    function show() {
        try { sessionStorage.setItem(KEY, "1"); } catch (e) { /* storage blocked */ }
        lastFocus = document.activeElement;
        ad.hidden = false;
        document.body.classList.add("nbw-open");
        // Next frame, so the fade and slide-in run.
        requestAnimationFrame(function () { ad.classList.add("is-shown"); });
        var closeBtn = ad.querySelector(".nbw-close");
        if (closeBtn) closeBtn.focus({ preventScroll: true });
    }

    function close() {
        if (ad.hidden) return;
        ad.classList.remove("is-shown");
        document.body.classList.remove("nbw-open");
        setTimeout(function () { ad.hidden = true; }, 350);
        if (lastFocus && typeof lastFocus.focus === "function") lastFocus.focus({ preventScroll: true });
    }

    ad.querySelectorAll("[data-nbw-close]").forEach(function (b) { b.addEventListener("click", close); });
    ad.addEventListener("click", function (e) { if (e.target === ad) close(); });
    document.addEventListener("keydown", function (e) { if (e.key === "Escape") close(); });

    setTimeout(show, 2000);
})();
