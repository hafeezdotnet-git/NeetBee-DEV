// NEET BEE dashboard behaviour: theme, search, notifications, mobile menu and chat button.
// Plain JavaScript, no external dependencies.
(function () {
    "use strict";

    var THEME_KEY = "neetbee-theme";
    var body = document.body;

    // Shows a short status message using the shared toast element.
    function toast(message) {
        var el = document.querySelector(".toast");
        if (!el) return;
        el.textContent = message;
        el.classList.add("show");
        clearTimeout(toast.timer);
        toast.timer = setTimeout(function () { el.classList.remove("show"); }, 2400);
    }

    // Theme: dark is the default unless the visitor saved "light".
    function applyTheme(theme) {
        body.classList.toggle("dark", theme === "dark");
        // The light stylesheet is only active in light mode, so the dark theme is untouched.
        var lightCss = document.getElementById("nb-light-css");
        if (lightCss) lightCss.disabled = theme === "dark";
    }

    function currentTheme() {
        return body.classList.contains("dark") ? "dark" : "light";
    }

    var savedTheme = null;
    try { savedTheme = localStorage.getItem(THEME_KEY); } catch (e) { /* storage blocked */ }
    applyTheme(savedTheme === "light" ? "light" : "dark");

    var themeBtn = document.querySelector(".theme-toggle");
    function syncThemeButton() {
        if (!themeBtn) return;
        var action = currentTheme() === "dark" ? "Switch to light mode" : "Switch to dark mode";
        themeBtn.setAttribute("aria-label", action);
        themeBtn.setAttribute("title", action);
        themeBtn.setAttribute("aria-pressed", currentTheme() === "dark" ? "true" : "false");
    }
    syncThemeButton();
    if (themeBtn) {
        themeBtn.addEventListener("click", function () {
            var next = currentTheme() === "dark" ? "light" : "dark";
            applyTheme(next);
            try { localStorage.setItem(THEME_KEY, next); } catch (e) { /* storage blocked */ }
            syncThemeButton();
            toast(next === "dark" ? "Dark mode on" : "Light mode on");
        });
    }

    // Search: Enter opens the most relevant Study page; Escape clears the box.
    var searchInput = document.getElementById("site-search");
    var routes = [
        { match: /audio|podcast|listen/i, url: "/Study/AudioLearning" },
        { match: /previous|year|paper/i, url: "/Study/PreviousYearPapers" },
        { match: /mock|test/i, url: "/Study/MockTests" },
        { match: /price|plan|pricing|subscribe/i, url: "/Study/Pricing" },
        { match: /course|topic|lesson|chapter/i, url: "/Study/Courses" }
    ];
    function runSearch() {
        if (!searchInput) return;
        var query = searchInput.value.trim();
        if (!query) { searchInput.focus(); return; }
        var target = "/Study/McqPractice";
        for (var i = 0; i < routes.length; i++) {
            if (routes[i].match.test(query)) { target = routes[i].url; break; }
        }
        window.location.href = target;
    }
    var searchToggle = document.querySelector("[data-nb-search-toggle]");
    var searchPanel = document.getElementById("nb-header-search");
    var searchWrap = searchToggle ? searchToggle.closest(".nb-search-wrap") : null;
    var searchTopbar = searchToggle ? searchToggle.closest(".nb-topbar") : null;
    function setSearch(open) {
        if (!searchToggle || !searchPanel || !searchTopbar) return;
        searchPanel.hidden = !open;
        searchTopbar.classList.toggle("nb-search-open", open);
        searchToggle.setAttribute("aria-expanded", open ? "true" : "false");
        searchToggle.setAttribute("aria-label", open ? "Close search" : "Open search");
        if (open && searchInput) searchInput.focus();
    }
    if (searchToggle) searchToggle.addEventListener("click", function (event) {
        event.stopPropagation();
        setSearch(searchPanel ? searchPanel.hidden : false);
    });
    var searchSubmit = document.querySelector("[data-nb-search-submit]");
    if (searchSubmit) searchSubmit.addEventListener("click", runSearch);
    if (searchInput) searchInput.addEventListener("keydown", function (event) {
        if (event.key === "Escape") { setSearch(false); searchToggle && searchToggle.focus(); }
        else if (event.key === "Enter") { event.preventDefault(); runSearch(); }
    });
    document.addEventListener("click", function (event) {
        if (searchWrap && !searchWrap.contains(event.target)) setSearch(false);
    });

    // Notifications popover.
    var notifyBtn = document.getElementById("nb-notify-btn");
    var notifyPanel = document.getElementById("nb-notify-panel");
    function setNotify(open) {
        if (!notifyBtn || !notifyPanel) return;
        notifyPanel.hidden = !open;
        notifyBtn.setAttribute("aria-expanded", open ? "true" : "false");
    }
    if (notifyBtn && notifyPanel) {
        notifyBtn.addEventListener("click", function (event) {
            event.stopPropagation();
            setNotify(notifyPanel.hidden);
        });
        document.addEventListener("click", function (event) {
            if (!notifyPanel.contains(event.target)) setNotify(false);
        });
    }

    // Mobile navigation drawer, with a backdrop and a close button.
    var menuBtn = document.querySelector("[data-nb-menu]");
    var sidebar = document.getElementById("nb-sidebar");
    var backdrop = document.getElementById("nb-backdrop");
    function setMenu(open) {
        if (!sidebar) return;
        sidebar.classList.toggle("open", open);
        if (menuBtn) menuBtn.setAttribute("aria-expanded", open ? "true" : "false");
        if (backdrop) backdrop.hidden = !open;
        body.classList.toggle("nb-menu-open", open);
    }
    if (menuBtn && sidebar) {
        menuBtn.addEventListener("click", function (event) {
            event.stopPropagation();
            setMenu(!sidebar.classList.contains("open"));
        });
    }
    document.querySelectorAll("[data-nb-close]").forEach(function (el) {
        el.addEventListener("click", function () { setMenu(false); });
    });
    if (backdrop) {
        backdrop.addEventListener("click", function () { setMenu(false); });
    }

    // Mobile header: the kebab button shows or hides the search box and account actions.
    var actionsBtn = document.querySelector("[data-nb-actions]");
    var topbar = actionsBtn ? actionsBtn.closest(".nb-topbar") : null;
    function setActions(open) {
        if (!topbar) return;
        topbar.classList.toggle("nb-actions-open", open);
        actionsBtn.setAttribute("aria-expanded", open ? "true" : "false");
        if (!open) setNotify(false);
    }
    if (actionsBtn && topbar) {
        actionsBtn.addEventListener("click", function (event) {
            event.stopPropagation();
            setActions(!topbar.classList.contains("nb-actions-open"));
        });
        // A tap outside the header closes the options.
        document.addEventListener("click", function (event) {
            if (!topbar.contains(event.target)) setActions(false);
        });
    }

    // Escape closes any open popover, the header options or the mobile menu.
    document.addEventListener("keydown", function (event) {
        if (event.key !== "Escape") return;
        setNotify(false);
        setSearch(false);
        setActions(false);
        setMenu(false);
    });

})();
