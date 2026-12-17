// Admin > Offers & Ads > Add / Edit: switches between image and HTML, suggests the size for the position and previews the offer.
(function () {
    var form = document.getElementById("of-form");
    if (!form) return;
    var $ = function (id) { return document.getElementById(id); };
    var width = $("of-width"), height = $("of-height"), file = $("of-image"), html = $("of-html"), box = $("of-preview"), sizeNote = $("of-image-size");
    var picked = null;                          // address of the image chosen now
    var current = form.dataset.image || null;   // image already saved
    var last = null;                            // the recommended size in use

    function checked(name) { return form.querySelector('input[name="' + name + '"]:checked'); }

    function position() {
        var p = checked("Placement");
        if (!p) return;
        audience();
        var d = p.dataset;
        // Follow the recommended size of the new position or device, unless the admin typed another size.
        var size = recommended();
        if (last && width.value === last.w && height.value === last.h) useSize(size);
        last = size;
        width.min = d.minW; width.max = d.maxW; height.min = d.minH; height.max = d.maxH;
        $("of-size-hint").textContent = "Recommended: " + size.w + " × " + size.h + " (allowed: " + d.minW + " to " + d.maxW + " wide, " + d.minH + " to " + d.maxH + " high). Smaller screens scale it down.";
    }
    // Pop-ups show only after login, so the other choices are locked while Interstitial is chosen.
    var audienceBefore = null;
    function audience() {
        var popup = checked("Placement").value === "interstitial", now = checked("Audience");
        if (popup && !audienceBefore) audienceBefore = now;
        form.querySelectorAll('input[name="Audience"]').forEach(function (n) {
            n.disabled = popup && n.value !== "after";
            if (popup && n.value === "after") n.checked = true;
        });
        if (!popup && audienceBefore) { audienceBefore.checked = true; audienceBefore = null; }
        $("of-after-only").hidden = !popup;
    }
    function recommended() {
        var d = checked("Placement").dataset, device = checked("Device");
        return device && device.value === "mobile" ? { w: d.mobileW, h: d.mobileH } : { w: d.w, h: d.h };
    }
    function useSize(d) { width.value = d.w; height.value = d.h; }

    function message(text) {
        box.style.height = "";
        box.innerHTML = "";
        var p = document.createElement("p");
        p.textContent = text;
        box.appendChild(p);
    }

    function preview() {
        var isHtml = checked("ContentType").value === "html";
        $("of-image-panel").hidden = isHtml;
        $("of-html-panel").hidden = !isHtml;
        html.required = isHtml;
        file.required = !isHtml && !current;
        file.disabled = isHtml;                 // a hidden file box must not stop the form from being saved

        var w = +width.value, h = +height.value, src = picked || current;
        if (!(w > 0 && h > 0)) return message("Enter a width and a height.");
        if (isHtml ? !html.value.trim() : !src) return message(isHtml ? "Type or paste the HTML to see it here." : "Choose an image to see it here.");

        var el;
        if (isHtml) {
            el = document.createElement("iframe");
            el.setAttribute("sandbox", "");     // no scripts, no access to the admin page
            el.title = "Offer preview";
            el.srcdoc = '<!doctype html><meta charset="utf-8"><style>html,body{margin:0;font-family:Arial,sans-serif}</style>' + html.value;
        } else {
            el = document.createElement("img");
            el.alt = "Offer preview";
            el.onload = function () {
                var iw = el.naturalWidth, ih = el.naturalHeight;
                var off = Math.abs(iw / ih - w / h) / (w / h) > 0.05;
                sizeNote.className = off ? "of-warn" : "";
                sizeNote.textContent = "This image is " + iw + " × " + ih + "." + (off ? " Its shape doesn't match " + w + " × " + h + ", so there will be empty space around it." : "");
            };
            el.src = src;
        }
        box.innerHTML = "";
        box.appendChild(el);
        var scale = Math.min(1, box.clientWidth / w);
        el.style.width = w + "px";
        el.style.height = h + "px";
        el.style.transform = "scale(" + scale + ")";
        box.style.height = Math.round(h * scale) + "px";
    }

    $("of-size-reset").addEventListener("click", function () { useSize(recommended()); preview(); });
    file.addEventListener("change", function () {
        if (picked) URL.revokeObjectURL(picked);
        var f = file.files[0];
        picked = f ? URL.createObjectURL(f) : null;
        sizeNote.textContent = "";
        preview();
    });
    function dates() { $("of-end").min = $("of-start").value; }
    $("of-start").addEventListener("change", dates);

    // Check the form here: each problem shows under its own field, and all of them next to the Save button.
    var errors = $("of-errors"), save = $("of-save"), link = $("of-link"), title = $("of-title"), start = $("of-start"), end = $("of-end");
    var fields = [title, start, end, width, height, file, link, html];
    form.noValidate = true;

    // The message for a field, or "" when it is fine. The server checks the same rules again.
    function problem(field) {
        var isHtml = checked("ContentType").value === "html", text = field.value.trim();
        if (field === title) return text ? "" : "Enter the offer name.";
        if (field === start) return text ? "" : "Enter the start date.";
        if (field === end) return !text ? "Enter the end date." : start.value && text < start.value ? "The end date must be the same as or after the start date." : "";
        if (field === width || field === height) {
            var name = field === width ? "width" : "height", n = Number(field.value);
            if (!text) return "Enter the " + name + ".";
            if (n < +field.min) return "The minimum " + name + " is " + field.min + " pixels.";
            if (n > +field.max) return "The maximum " + name + " is " + field.max + " pixels.";
            return n % 1 ? "The " + name + " must be a whole number." : "";
        }
        if (field === file) {
            var f = file.files[0];
            if (isHtml) return "";
            if (!f) return current ? "" : "Choose an image to upload.";
            if (!/^image\/(png|jpeg|webp|gif)$/.test(f.type)) return "Upload a PNG, JPG, WebP or GIF image.";
            return f.size > 2 * 1024 * 1024 ? "The image must be 2 MB or smaller." : "";
        }
        if (field === link) return isHtml || !text || /^(https?:\/\/[^\s\/]|\/(?![\/\\]))/i.test(text) ? "" : "The link must start with https://, http:// or / (a page on this website).";
        if (field === html) {
            if (!isHtml) return "";
            if (!text) return "Enter the HTML.";
            return /<script\b|javascript\s*:|<[^>]+\son[a-z]+\s*=/i.test(text) ? "Scripts aren't allowed (<script>, onclick and similar, or javascript: links)." : "";
        }
        return "";
    }

    // Shows or clears the message under the field. Returns it.
    function show(field) {
        var text = problem(field), id = field.id + "-error", note = $(id);
        field.dataset.touched = "1";
        field.classList.toggle("is-bad", !!text);
        if (text) field.setAttribute("aria-invalid", "true"); else field.removeAttribute("aria-invalid");
        if (text && !note) {
            note = document.createElement("p");
            note.id = id;
            note.className = "of-error";
            field.insertAdjacentElement("afterend", note);
            field.setAttribute("aria-describedby", id);
        }
        if (note) { note.textContent = text; note.hidden = !text; }
        return text;
    }
    // Only one bottom ad can show at a time: warns when another enabled one would reach the same visitors on the same days.
    var bottomAds = [];
    try { bottomAds = JSON.parse($("of-bottom-ads").value) || []; } catch (e) { /* the server checks it too */ }
    function clash() {
        function shared(a, b) { return a === b || a === "both" || b === "both"; }
        if (checked("Placement").value !== "bottom" || !$("of-active").checked || !start.value || !end.value) return "";
        var who = checked("Audience").value, device = checked("Device").value;
        var other = bottomAds.filter(function (o) {
            return o.start <= end.value && o.end >= start.value && shared(o.audience, who) && shared(o.device, device);
        })[0];
        return other ? "Only one bottom ad can show at a time. \"" + other.title + "\" already runs for the same visitors on these dates. Disable it first, or choose other dates, another audience or another device." : "";
    }
    function showClash() { var text = clash(); $("of-clash").textContent = text; $("of-clash").hidden = !text; return text; }
    function list() {
        var found = fields.map(problem).concat(showClash()).filter(Boolean);
        errors.hidden = !found.length;
        errors.innerHTML = "";
        (found.length ? ["The offer was not saved. Please fix this first:"] : []).concat(found.map(function (t) { return "• " + t; })).forEach(function (t) {
            var line = document.createElement("div");
            line.textContent = t;
            errors.appendChild(line);
        });
        return found.length;
    }

    // After leaving a field, or after a first try to save, messages follow what is typed.
    function recheck() {
        fields.forEach(function (f) { if (f.dataset.touched) show(f); });
        showClash();
        if (!errors.hidden) list();
    }
    // A message can move the Save button, so while a mouse button or finger is down it waits; otherwise that click would miss.
    var pressing = false, waiting = [];
    document.addEventListener("pointerdown", function () { pressing = true; }, true);
    function released() {
        setTimeout(function () {
            pressing = false;
            waiting.splice(0).forEach(show);
        }, 50);
    }
    document.addEventListener("pointerup", released, true);
    document.addEventListener("pointercancel", released, true);
    form.addEventListener("focusout", function (e) {
        if (fields.indexOf(e.target) < 0 || e.target === file) return;
        if (pressing) waiting.push(e.target); else show(e.target);
    });
    form.addEventListener("input", recheck);
    form.addEventListener("change", recheck);
    file.addEventListener("change", function () { show(file); });

    form.addEventListener("submit", function (e) {
        fields.forEach(show);
        if (list()) {
            e.preventDefault();
            (fields.filter(problem)[0] || checked("Placement")).focus();
            return;
        }
        save.disabled = true;
        save.textContent = "Saving…";
    });
    addEventListener("pageshow", function () { save.disabled = false; save.textContent = "Save offer"; });

    var timer;
    // The preview changes height, which moves the Save button too, so it also waits for the mouse or finger to lift.
    function previewLater() {
        if (pressing) timer = setTimeout(previewLater, 100); else preview();
    }
    form.addEventListener("input", function (e) {
        if (e.target === file) return;
        if (e.target.name === "Placement" || e.target.name === "Device") position();
        clearTimeout(timer);
        timer = setTimeout(previewLater, 250);
    });
    addEventListener("resize", preview);
    var active = $("of-active");
    function enabled() { $("of-active-text").textContent = active.checked ? "Offer enabled" : "Offer disabled"; }
    active.addEventListener("change", enabled);
    position(); dates(); preview(); enabled(); showClash();
})();
