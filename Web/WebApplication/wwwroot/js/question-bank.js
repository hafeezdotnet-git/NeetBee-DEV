// Questions & Answers: subject, year, rows and answers-only changes reload the list from page 1.
(function () {
    var form = document.getElementById("qb-filters");
    if (!form) return;
    document.querySelectorAll(".qb-save").forEach(function (btn) {
        var data = null;
        try { data = JSON.parse(btn.dataset.question); } catch (e) { data = null; }
        if (window.NeetbeeSaved && data) btn.setAttribute("aria-pressed", window.NeetbeeSaved.has(data.id) ? "true" : "false");
        btn.addEventListener("click", function () {
            if (!window.NeetbeeSaved || !data) return;
            var on = btn.getAttribute("aria-pressed") !== "true";
            if (on) window.NeetbeeSaved.save(data); else window.NeetbeeSaved.remove(data.id);
            btn.setAttribute("aria-pressed", on ? "true" : "false");
        });
    });
    form.querySelectorAll("select, input[type=checkbox]").forEach(function (control) {
        control.addEventListener("change", function () { form.submit(); });
    });
})();
