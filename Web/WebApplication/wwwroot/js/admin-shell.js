// Admin header: close the profile menu when the user clicks elsewhere or presses Escape.
(function () {
    'use strict';
    if (window.nbAdminShellLoaded) return;
    window.nbAdminShellLoaded = true;

    document.addEventListener('click', function (event) {
        var profile = document.querySelector('.as-profile');
        if (profile && profile.open && !profile.contains(event.target)) {
            profile.open = false;
        }
    });

    document.addEventListener('keydown', function (event) {
        if (event.key !== 'Escape') return;
        var profile = document.querySelector('.as-profile');
        if (profile && profile.open) profile.open = false;
    });
})();
