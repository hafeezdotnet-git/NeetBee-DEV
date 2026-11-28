// Help & Support page: search filter and FAQ accordion.
(function () {
    var input = document.getElementById("hs-search");
    var empty = document.getElementById("hs-empty");
    var items = document.querySelectorAll("[data-hs-item]");

    function filter() {
        var query = (input ? input.value : "").trim().toLowerCase();
        var shown = 0;
        items.forEach(function (item) {
            var match = !query || item.textContent.toLowerCase().indexOf(query) !== -1;
            item.hidden = !match;
            if (match) shown++;
        });
        if (empty) empty.hidden = shown > 0 || !query;
    }

    if (input) input.addEventListener("input", filter);

    document.querySelectorAll(".hs-faq-q").forEach(function (button) {
        button.addEventListener("click", function () {
            var faq = button.closest(".hs-faq");
            var open = !faq.classList.contains("is-open");
            faq.classList.toggle("is-open", open);
            button.setAttribute("aria-expanded", String(open));
        });
    });
})();
