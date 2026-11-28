// Stops users copying page content: blocks copy/cut/drag, the right-click menu and the
// Ctrl+C / Ctrl+X / Ctrl+A / Ctrl+U / Ctrl+S shortcuts. Form fields still allow typing and pasting.
(function () {
    function isField(target) {
        return !!(target && target.closest && target.closest("input, textarea, select, [contenteditable='true']"));
    }

    document.addEventListener("copy", function (e) { if (!isField(e.target)) e.preventDefault(); });
    document.addEventListener("cut", function (e) { if (!isField(e.target)) e.preventDefault(); });
    document.addEventListener("dragstart", function (e) { if (!isField(e.target)) e.preventDefault(); });
    document.addEventListener("contextmenu", function (e) { if (!isField(e.target)) e.preventDefault(); });

    document.addEventListener("keydown", function (e) {
        if (!(e.ctrlKey || e.metaKey) || isField(e.target)) return;
        var key = (e.key || "").toLowerCase();
        if (key === "c" || key === "x" || key === "a" || key === "u" || key === "s") {
            e.preventDefault();
        }
    });
})();
