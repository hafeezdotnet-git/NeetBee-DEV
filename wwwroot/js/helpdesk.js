// Helpdesk pages: the raise-ticket form (character count, drag & drop, chosen file name)
// (the delete confirmation is in confirm-dialog.js).
(function () {
    var textarea = document.querySelector(".rt-textarea textarea");
    var counter = document.getElementById("rt-count");
    if (textarea && counter) {
        var updateCount = function () { counter.textContent = String(textarea.value.length); };
        textarea.addEventListener("input", updateCount);
        updateCount();
    }

    var input = document.getElementById("Image");
    var drop = document.getElementById("rt-drop");
    var fileName = document.getElementById("rt-file-name");
    var defaultText = fileName ? fileName.textContent : "";

    var showFile = function (file) {
        if (!fileName) return;
        fileName.textContent = file
            ? file.name + " (" + Math.max(1, Math.round(file.size / 1024)) + " KB)"
            : defaultText;
    };

    if (input) {
        input.addEventListener("change", function () { showFile(input.files && input.files[0]); });
    }

    if (drop && input) {
        ["dragenter", "dragover"].forEach(function (type) {
            drop.addEventListener(type, function (event) { event.preventDefault(); drop.classList.add("is-over"); });
        });
        ["dragleave", "drop"].forEach(function (type) {
            drop.addEventListener(type, function (event) { event.preventDefault(); drop.classList.remove("is-over"); });
        });
        drop.addEventListener("drop", function (event) {
            var file = event.dataTransfer && event.dataTransfer.files[0];
            if (!file) return;
            var transfer = new DataTransfer();
            transfer.items.add(file);
            input.files = transfer.files;
            showFile(file);
        });
    }
})();

// Confirmations for data-confirm forms are handled by confirm-dialog.js.

// Filters on the tickets page submit as soon as a dropdown changes.
document.querySelectorAll("form[data-autosubmit] select").forEach(function (select) {
    select.addEventListener("change", function () { select.form.submit(); });
});

// View ticket page: the reply character count and the chosen attachment name.
(function () {
    var reply = document.querySelector(".vt-textarea textarea");
    var count = document.getElementById("vt-count");
    if (reply && count) {
        var updateCount = function () { count.textContent = String(reply.value.length); };
        reply.addEventListener("input", updateCount);
        updateCount();
    }

    var file = document.getElementById("vt-attachment");
    var hint = document.getElementById("vt-file-name");
    if (file && hint) {
        var defaultText = hint.textContent;
        file.addEventListener("change", function () {
            var chosen = file.files && file.files[0];
            hint.textContent = chosen
                ? chosen.name + " (" + Math.max(1, Math.round(chosen.size / 1024)) + " KB)"
                : defaultText;
        });
    }
})();
