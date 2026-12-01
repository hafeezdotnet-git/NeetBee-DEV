/* Subject switches on the Performance Test and Mock Test setup pages. */
(function () {
    var toggles = document.querySelectorAll('[data-subject-toggle]');
    if (!toggles.length) return;

    var button = document.getElementById('ms-create-btn');
    var hint = document.getElementById('ms-hint');
    var totalQuestions = document.getElementById('ms-total-questions');
    var totalMarks = document.getElementById('ms-total-marks');
    var bannerQuestions = document.getElementById('ms-banner-questions');
    var bannerMarks = document.getElementById('ms-banner-marks');

    function update() {
        var questions = 0, marks = 0, on = 0;
        toggles.forEach(function (t) {
            var row = t.closest('.ms-row');
            if (row) row.classList.toggle('is-off', !t.checked);
            if (t.checked) {
                on++;
                questions += parseInt(t.dataset.questions, 10) || 0;
                marks += parseInt(t.dataset.marks, 10) || 0;
            }
        });
        totalQuestions.textContent = questions;
        totalMarks.textContent = marks;
        bannerQuestions.textContent = questions;
        bannerMarks.textContent = marks;
        button.disabled = on === 0;
        hint.hidden = on !== 0;
    }

    toggles.forEach(function (t) { t.addEventListener('change', update); });
    update();
})();
