// Member dashboard: tick Today's Plan tasks without leaving the page (POST /api/planner/tasks/{id}/complete).
(function () {
    "use strict";

    var box = document.getElementById("md-today");
    if (!box) return;
    var tokenInput = document.querySelector('input[name="__RequestVerificationToken"]');
    var token = tokenInput ? tokenInput.value : "";

    function toast(message) {
        var el = document.querySelector(".toast");
        if (!el) return;
        el.textContent = message;
        el.classList.add("show");
        clearTimeout(toast.timer);
        toast.timer = setTimeout(function () { el.classList.remove("show"); }, 2600);
    }

    function updateCounts() {
        var items = box.querySelectorAll(".pl-task");
        var done = box.querySelectorAll(".pl-task.is-done").length;
        var doneEl = box.querySelector("[data-today-done]");
        var pendingEl = box.querySelector("[data-today-pending]");
        var meter = box.querySelector("[data-today-meter]");
        if (doneEl) doneEl.textContent = done;
        if (pendingEl) pendingEl.textContent = items.length - done;
        if (meter) meter.style.width = (items.length ? Math.round(100 * done / items.length) : 0) + "%";
    }

    box.addEventListener("change", function (e) {
        if (!e.target.matches("[data-complete]")) return;
        var input = e.target;
        var item = input.closest("[data-id]");
        var checked = input.checked;
        input.disabled = true;
        item.classList.toggle("is-done", checked);
        updateCounts();

        fetch("/api/planner/tasks/" + item.getAttribute("data-id") + "/complete", {
            method: "POST",
            credentials: "same-origin",
            headers: { "Content-Type": "application/json", "Accept": "application/json", "RequestVerificationToken": token },
            body: JSON.stringify({ isCompleted: checked })
        }).then(function (res) {
            return res.json().catch(function () { return {}; }).then(function (data) {
                if (!res.ok) throw new Error(data.error || "Could not update the task. Please try again.");
                return data;
            });
        }).then(function (data) {
            if (data.chapterCompleted) toast("Chapter completed: " + data.chapterCompleted + " 🎉");
            else toast(checked ? "Nice work! Task completed." : "Task marked as not done");
        }).catch(function (err) {
            input.checked = !checked;
            item.classList.toggle("is-done", !checked);
            updateCounts();
            toast(err.message);
        }).then(function () { input.disabled = false; });
    });
})();
