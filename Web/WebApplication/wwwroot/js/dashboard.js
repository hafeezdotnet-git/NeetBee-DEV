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

    // Search the member-visible sidebar menu and navigate to the chosen result.
    var searchInput = document.getElementById("site-search");
    var suggestions = document.getElementById("nb-search-suggestions");
    var menuItems = Array.prototype.map.call(document.querySelectorAll("#nb-sidebar .nb-nav a"), function (link) {
        var name = link.querySelector(".nb-nav-name");
        var description = link.querySelector(".nb-nav-desc");
        return { label: (name ? name.textContent : link.textContent).trim(), description: description ? description.textContent.trim() : "", href: link.href };
    });
    var activeSuggestion = -1;
    function closeSuggestions() {
        if (!suggestions || !searchInput) return;
        suggestions.hidden = true;
        searchInput.setAttribute("aria-expanded", "false");
        searchInput.removeAttribute("aria-activedescendant");
        activeSuggestion = -1;
    }
    function selectSuggestion(index) {
        var option = suggestions && suggestions.querySelectorAll("[role=option]")[index];
        if (option && option.dataset.href) window.location.assign(option.dataset.href);
    }
    function showSuggestions() {
        if (!searchInput || !suggestions) return;
        var query = searchInput.value.trim().toLocaleLowerCase();
        suggestions.replaceChildren();
        activeSuggestion = -1;
        if (!query) { closeSuggestions(); return; }
        var matches = menuItems.filter(function (item) {
            return (item.label + " " + item.description).toLocaleLowerCase().includes(query);
        }).slice(0, 8);
        if (!matches.length) {
            var empty = document.createElement("div");
            empty.className = "nb-search-empty";
            empty.textContent = "No matching menus";
            suggestions.appendChild(empty);
        } else {
            matches.forEach(function (item, index) {
                var option = document.createElement("button");
                option.type = "button";
                option.id = "nb-search-option-" + index;
                option.className = "nb-search-option";
                option.setAttribute("role", "option");
                option.setAttribute("aria-selected", "false");
                option.dataset.href = item.href;
                var label = document.createElement("span");
                label.textContent = item.label;
                option.appendChild(label);
                if (item.description) {
                    var detail = document.createElement("small");
                    detail.textContent = item.description;
                    option.appendChild(detail);
                }
                option.addEventListener("mousedown", function (event) { event.preventDefault(); });
                option.addEventListener("click", function () { selectSuggestion(index); });
                suggestions.appendChild(option);
            });
        }
        suggestions.hidden = false;
        searchInput.setAttribute("aria-expanded", "true");
    }
    function highlightSuggestion(index) {
        if (!suggestions) return;
        var options = suggestions.querySelectorAll("[role=option]");
        if (!options.length) return;
        activeSuggestion = (index + options.length) % options.length;
        Array.prototype.forEach.call(options, function (option, i) {
            option.setAttribute("aria-selected", i === activeSuggestion ? "true" : "false");
        });
        searchInput.setAttribute("aria-activedescendant", options[activeSuggestion].id);
    }
    var searchToggle = document.querySelector("[data-nb-search-toggle]");
    var searchPanel = document.getElementById("nb-header-search");
    var searchWrap = searchToggle ? searchToggle.closest(".nb-search-wrap") : null;
    var searchTopbar = searchToggle ? searchToggle.closest(".nb-topbar") : null;
    function setSearch(open) {
        if (!searchToggle || !searchPanel || !searchTopbar) return;
        searchPanel.hidden = !open;
        if (!open) closeSuggestions();
        searchTopbar.classList.toggle("nb-search-open", open);
        searchToggle.setAttribute("aria-expanded", open ? "true" : "false");
        searchToggle.setAttribute("aria-label", open ? "Close search" : "Open search");
        if (open && searchInput) searchInput.focus();
    }
    if (searchToggle) searchToggle.addEventListener("click", function (event) {
        event.stopPropagation();
        setSearch(searchPanel ? searchPanel.hidden : false);
    });
    if (searchInput) {
        searchInput.addEventListener("input", showSuggestions);
        searchInput.addEventListener("keydown", function (event) {
            if (event.key === "Escape") { closeSuggestions(); setSearch(false); searchToggle && searchToggle.focus(); }
            else if (event.key === "ArrowDown") { event.preventDefault(); if (suggestions.hidden) showSuggestions(); highlightSuggestion(activeSuggestion + 1); }
            else if (event.key === "ArrowUp") { event.preventDefault(); highlightSuggestion(activeSuggestion < 0 ? 0 : activeSuggestion - 1); }
            else if (event.key === "Enter") {
                event.preventDefault();
                if (activeSuggestion >= 0) selectSuggestion(activeSuggestion);
                else if (suggestions && suggestions.querySelector("[role=option]")) selectSuggestion(0);
            }
        });
    }
    var searchSubmit = document.querySelector("[data-nb-search-submit]");
    if (searchSubmit) searchSubmit.addEventListener("click", function () {
        if (suggestions && suggestions.querySelector("[role=option]")) selectSuggestion(activeSuggestion >= 0 ? activeSuggestion : 0);
        else if (searchInput) searchInput.focus();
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
