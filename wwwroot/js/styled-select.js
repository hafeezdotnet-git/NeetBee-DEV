// Styled dropdowns for any page: replaces the browser's list with a panel in the page design.
// Add data-styled to a <select>. It stays in the form (hidden), so its value is still posted and its change event still fires.
// When page script changes options or sets .value in code, call window.refreshStyledSelect(select) afterwards.
(function () {
    function enhance(select) {
        if (select.dataset.styledReady) return;
        select.dataset.styledReady = "1";

        var host = select.parentElement;
        host.classList.add("cs-host");
        select.hidden = true;

        var button = document.createElement("button");
        button.type = "button";
        button.className = "cs-button";
        button.setAttribute("aria-haspopup", "listbox");
        button.setAttribute("aria-expanded", "false");
        var label = document.createElement("span");
        label.className = "cs-label";
        button.appendChild(label);

        var menu = document.createElement("ul");
        menu.className = "cs-menu";
        menu.setAttribute("role", "listbox");
        menu.hidden = true;
        // Clicks inside the panel must not pass through to a wrapping <label> and open the hidden select.
        menu.addEventListener("click", function (event) { event.preventDefault(); });

        host.insertBefore(button, select.nextSibling);
        host.insertBefore(menu, button.nextSibling);

        var items = [];

        // Shows the select's current choice on the button and marks it in the panel.
        function sync() {
            var current = select.options[select.selectedIndex];
            label.textContent = current ? current.textContent : "";
            items.forEach(function (item, i) {
                var selected = i === select.selectedIndex;
                item.classList.toggle("is-selected", selected);
                item.setAttribute("aria-selected", String(selected));
            });
        }

        // Rebuilds the panel from the select's options, then syncs.
        function rebuild() {
            menu.innerHTML = "";
            items = Array.prototype.map.call(select.options, function (option, index) {
                var item = document.createElement("li");
                item.className = "cs-option";
                item.setAttribute("role", "option");
                item.textContent = option.textContent;
                item.addEventListener("mousedown", function (event) {
                    event.preventDefault();
                    choose(index);
                    close();
                });
                menu.appendChild(item);
                return item;
            });
            sync();
        }

        function choose(index) {
            if (index < 0 || index >= items.length) return;
            if (select.selectedIndex !== index) {
                select.selectedIndex = index;
                select.dispatchEvent(new Event("change", { bubbles: true }));
            }
            sync();
        }

        function open() {
            sync();
            menu.hidden = false;
            button.setAttribute("aria-expanded", "true");
            host.classList.add("is-open");
        }

        function close() {
            menu.hidden = true;
            button.setAttribute("aria-expanded", "false");
            host.classList.remove("is-open");
        }

        button.addEventListener("click", function () {
            if (menu.hidden) open(); else close();
        });

        button.addEventListener("keydown", function (event) {
            if (event.key === "ArrowDown" || event.key === "ArrowUp") {
                event.preventDefault();
                if (menu.hidden) open();
                else choose(select.selectedIndex + (event.key === "ArrowDown" ? 1 : -1));
            } else if (event.key === "Enter" || event.key === " ") {
                event.preventDefault();
                if (menu.hidden) open(); else close();
            } else if (event.key === "Escape" || event.key === "Tab") {
                close();
            }
        });

        document.addEventListener("mousedown", function (event) {
            if (!host.contains(event.target)) close();
        });

        // Changes made by the browser or by script that fires change/input keep the button in step.
        select.addEventListener("change", sync);
        select.addEventListener("input", sync);
        // Options added or removed by script rebuild the panel.
        new MutationObserver(rebuild).observe(select, { childList: true, subtree: true, characterData: true });

        select.__styledRefresh = rebuild;
        rebuild();
    }

    // Page scripts call this after they set .value or change the options in code.
    window.refreshStyledSelect = function (select) {
        if (select && select.__styledRefresh) select.__styledRefresh();
    };

    document.querySelectorAll("select[data-styled]").forEach(enhance);
})();
