// Saved questions, kept in this browser. Used by Voice Q&A bookmarks, the Questions & Answers "Save" button and the Saved Questions page.
window.NeetbeeSaved = (function () {
    var KEY = "neetbee-saved-questions";

    function read() {
        try {
            var list = JSON.parse(localStorage.getItem(KEY) || "[]");
            return Array.isArray(list) ? list : [];
        } catch (e) { return []; }
    }
    function write(list) {
        try { localStorage.setItem(KEY, JSON.stringify(list)); } catch (e) { /* storage blocked */ }
    }
    function has(id) {
        return read().some(function (q) { return String(q.id) === String(id); });
    }
    // Accepts a question object or its JSON text.
    function save(question) {
        var q = null;
        try { q = typeof question === "string" ? JSON.parse(question || "null") : question; } catch (e) { q = null; }
        if (!q || q.id == null) return;
        var list = read().filter(function (x) { return String(x.id) !== String(q.id); });
        list.push(Object.assign({}, q, { savedAt: Date.now() }));
        write(list);
    }
    function remove(id) {
        write(read().filter(function (q) { return String(q.id) !== String(id); }));
    }
    return { read: read, has: has, save: save, remove: remove };
})();
