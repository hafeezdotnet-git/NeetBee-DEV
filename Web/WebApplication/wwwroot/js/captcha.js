// Security check (captcha) on the sign-in, register, email-code and password-reset pages.
// Loads a new check when the page opens without one, and when the refresh button is pressed.
(function () {
    var NEW_CAPTCHA_URL = '/Account/NewCaptcha';

    function setStatus(message) {
        var status = document.getElementById('captcha-status');
        if (status) status.textContent = message || '';
    }

    function setImage(src) {
        var row = document.querySelector('.captcha-row');
        if (!row) return;
        var img = row.querySelector('.captcha-image');
        if (!img) {
            img = document.createElement('img');
            img.className = 'captcha-image';
            img.alt = 'Security check';
            row.insertBefore(img, row.firstChild);
        }
        img.src = src;
    }

    async function loadCaptcha(button) {
        if (button) button.disabled = true;
        setStatus('Loading a new security check…');
        try {
            var response = await fetch(NEW_CAPTCHA_URL, { headers: { 'Accept': 'application/json' } });
            var challenge = await response.json().catch(function () { return {}; });
            if (!response.ok) throw new Error(challenge.error || 'The security check could not be loaded. Please try again.');
            document.getElementById('CaptchaId').value = challenge.id;
            setImage(challenge.image);
            document.getElementById('CaptchaAnswer').value = '';
            setStatus('New security check loaded.');
        } catch (error) {
            setStatus(error.message || 'The security check could not be loaded. Please try again.');
        } finally {
            if (button) button.disabled = false;
        }
    }

    document.addEventListener('click', function (event) {
        var button = event.target.closest ? event.target.closest('#captcha-refresh') : null;
        if (!button) return;
        event.preventDefault();
        loadCaptcha(button);
    });

    document.addEventListener('DOMContentLoaded', function () {
        var row = document.querySelector('.captcha-row');
        if (row && !row.querySelector('.captcha-image') && document.getElementById('CaptchaId')) {
            loadCaptcha(document.getElementById('captcha-refresh'));
        }
    });
})();
