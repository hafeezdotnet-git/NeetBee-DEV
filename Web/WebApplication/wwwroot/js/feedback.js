// Feedback page: shows what the chosen stars mean, counts the comment, and stops a double send.
(function () {
    var form = document.getElementById("fb-form");
    if (!form) return;

    var text = document.getElementById("fb-rating-text");
    var comment = document.getElementById("Comment");
    var count = document.getElementById("fb-count");

    function showRating() {
        var chosen = form.querySelector("input[name=Rating]:checked");
        text.textContent = chosen ? chosen.getAttribute("data-label") : "Choose your rating";
    }
    function showCount() { count.textContent = comment.value.length; }

    showRating();
    showCount();
    form.addEventListener("change", showRating);
    comment.addEventListener("input", showCount);
    form.addEventListener("submit", function () {
        form.querySelector("button[type=submit]").disabled = true;
    });
    // Back button: the browser can restore the page with the button still disabled.
    window.addEventListener("pageshow", function () {
        form.querySelector("button[type=submit]").disabled = false;
        showRating();
        showCount();
    });
})();
