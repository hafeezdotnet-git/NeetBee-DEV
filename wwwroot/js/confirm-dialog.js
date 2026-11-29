// Styled confirmation for any form marked with data-confirm.
// data-confirm = the message; optional data-confirm-title, data-confirm-ok (button label) and data-confirm-cancel.
// The form is submitted only after the person presses the confirm button.
(function () {
    // Load once per page, even if a page also includes this script.
    if (window.nbConfirmLoaded) return;
    window.nbConfirmLoaded = true;

    var ICONS = {
        delete: '<svg viewBox="0 0 24 24"><path d="M3 6h18M8 6V4h8v2M6 6l1 14h10l1-14"/><path d="M10 11v5M14 11v5"/></svg>',
        logout: '<svg viewBox="0 0 24 24"><path d="M14 4h4a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2h-4"/><path d="M10 8l-4 4 4 4M6 12h11"/></svg>'
    };
    var overlay, card, iconEl, titleEl, textEl, okBtn, cancelBtn;
    var pendingForm = null;
    var returnFocus = null;

    function build() {
        overlay = document.createElement("div");
        overlay.className = "nb-confirm";
        overlay.hidden = true;
        overlay.innerHTML =
            '<div class="nb-confirm-card" role="alertdialog" aria-modal="true" aria-labelledby="nb-confirm-title" aria-describedby="nb-confirm-text">' +
            '<div class="nb-confirm-icon" aria-hidden="true"></div>' +
            '<h2 id="nb-confirm-title"></h2>' +
            '<p id="nb-confirm-text"></p>' +
            '<div class="nb-confirm-actions">' +
            '<button type="button" class="nb-confirm-cancel"></button>' +
            '<button type="button" class="nb-confirm-ok"></button>' +
            '</div></div>';
        document.body.appendChild(overlay);
        card = overlay.querySelector(".nb-confirm-card");
        iconEl = overlay.querySelector(".nb-confirm-icon");
        titleEl = overlay.querySelector("#nb-confirm-title");
        textEl = overlay.querySelector("#nb-confirm-text");
        okBtn = overlay.querySelector(".nb-confirm-ok");
        cancelBtn = overlay.querySelector(".nb-confirm-cancel");

        cancelBtn.addEventListener("click", close);
        okBtn.addEventListener("click", function () {
            var form = pendingForm;
            pendingForm = null;
            close();
            if (form) {
                form.dataset.confirmed = "1";
                if (form.requestSubmit) form.requestSubmit(); else form.submit();
            }
        });
        overlay.addEventListener("click", function (event) {
            if (event.target === overlay) close();
        });
        overlay.addEventListener("keydown", function (event) {
            if (event.key === "Escape") {
                event.preventDefault();
                close();
            } else if (event.key === "Tab") {
                // Keep keyboard focus inside the dialog.
                var first = cancelBtn, last = okBtn;
                if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
                else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
            }
        });
    }

    function open(form) {
        if (!overlay) build();
        pendingForm = form;
        returnFocus = document.activeElement;
        var kind = form.getAttribute("data-confirm-icon") || "delete";
        iconEl.innerHTML = ICONS[kind] || ICONS.delete;
        card.classList.toggle("is-logout", kind === "logout");
        titleEl.textContent = form.getAttribute("data-confirm-title") || "Are you sure?";
        textEl.textContent = form.getAttribute("data-confirm") || "";
        okBtn.textContent = form.getAttribute("data-confirm-ok") || "Confirm";
        cancelBtn.textContent = form.getAttribute("data-confirm-cancel") || "Cancel";
        overlay.hidden = false;
        requestAnimationFrame(function () { overlay.classList.add("is-open"); });
        cancelBtn.focus();
    }

    function close() {
        pendingForm = null;
        if (!overlay || overlay.hidden) return;
        overlay.classList.remove("is-open");
        overlay.hidden = true;
        if (returnFocus && returnFocus.focus) returnFocus.focus();
        returnFocus = null;
    }

    // Capture phase, so the confirmation runs before any other submit handler.
    document.addEventListener("submit", function (event) {
        var form = event.target;
        if (!(form instanceof HTMLFormElement) || !form.hasAttribute("data-confirm")) return;
        if (form.dataset.confirmed === "1") {
            delete form.dataset.confirmed;
            return;
        }
        event.preventDefault();
        open(form);
    }, true);
})();
