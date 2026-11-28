// Interstitial offer: shown once per browser session on dashboard pages (jQuery). Closing it, or choosing "Remind me later", hides it for the session.
(function ($) {
    if (!$) return;
    var $box = $("#nb-interstitial");
    if (!$box.length) return;
    var KEY = "neetbee-interstitial-dismissed";
    try { if (sessionStorage.getItem(KEY)) return; } catch (e) { /* storage blocked: show it */ }

    function remember() {
        try { sessionStorage.setItem(KEY, "1"); } catch (e) { /* storage blocked */ }
    }
    function close() {
        remember();
        $box.prop("hidden", true);
        $("body").removeClass("nb-int-open");
    }

    $box.prop("hidden", false);
    $("body").addClass("nb-int-open");
    $box.find("[data-int-close]").on("click", close);
    $box.find(".nb-int-upgrade").on("click", remember);
    $box.on("click", function (event) { if (event.target === this) close(); });
    $(document).on("keydown", function (event) {
        if (event.key === "Escape" && !$box.prop("hidden")) close();
    });
    $box.find(".nb-int-x").trigger("focus");
})(window.jQuery);
