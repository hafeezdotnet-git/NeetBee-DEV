// Tells the sign-up page, as the user types, whether the user name or email address is already registered.
// The server still checks both again when the form is submitted.
(function () {
    'use strict';

    var userName = document.getElementById('UserName');
    var email = document.getElementById('Email');
    if (!userName || !email) return;

    var nameMessage = document.getElementById('UserName-availability');
    var emailMessage = document.getElementById('Email-availability');
    var token = document.querySelector('input[name="__RequestVerificationToken"]');
    var timer = null;

    function show(element, text) {
        if (element) element.textContent = text || '';
    }

    function check() {
        var name = userName.value.trim();
        var address = email.value.trim();
        if (!name) show(nameMessage, '');
        if (!address) show(emailMessage, '');
        if (!name && !address) return;

        var body = new URLSearchParams();
        body.append('userName', name);
        body.append('email', address);
        if (token) body.append('__RequestVerificationToken', token.value);

        fetch('/Account/CheckAvailability', { method: 'POST', body: body, credentials: 'same-origin' })
            .then(function (response) { return response.ok ? response.json() : null; })
            .then(function (data) {
                if (!data) return;
                // Ignore an answer if the user has typed something else since the request was sent.
                if (name === userName.value.trim()) {
                    show(nameMessage, data.userNameTaken ? 'This user name is already taken. Please try another user name.' : '');
                }
                if (address === email.value.trim()) {
                    show(emailMessage, data.emailTaken ? 'This email ID is already registered. Please try another email ID.' : '');
                }
            })
            .catch(function () { /* Advisory only. The form still checks on submit. */ });
    }

    function schedule() {
        clearTimeout(timer);
        timer = setTimeout(check, 500);
    }

    userName.addEventListener('input', schedule);
    email.addEventListener('input', schedule);
    userName.addEventListener('blur', check);
    email.addEventListener('blur', check);
    if (userName.value.trim() || email.value.trim()) check();
})();
