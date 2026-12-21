// Shows the offers set in Admin > Offers & Ads. The site has no other ads.
//   Top: every live offer, sliding one after another, with left and right buttons.
//   Bottom: one offer only, the newest. Interstitial: a pop-up, the newest one not yet seen on this visit.
// The server sends only today's offers for this visitor (before or after login); the device is checked here.
// HTML offers sit in a sandboxed frame: their scripts never run and they cannot reach the page.
(function () {
    if (window.nbOffersLoaded) return;
    window.nbOffersLoaded = true;

    var KEY = "neetbee-offers-closed";
    var closed = {};
    try { closed = JSON.parse(sessionStorage.getItem(KEY) || "{}") || {}; } catch (e) { /* storage blocked */ }
    function keyOf(o) { return o.id + ":" + o.version; }
    function remember(o) {
        closed[keyOf(o)] = 1;
        try { sessionStorage.setItem(KEY, JSON.stringify(closed)); } catch (e) { /* storage blocked */ }
    }

    // Phones (and the NEET BEE app on them) are "mobile"; computers and iPads are "web".
    var isMobile = /Android|iPhone|iPod/i.test(navigator.userAgent) || matchMedia("(max-width: 767px)").matches;

    // No pop-up over the sign-in code, password and profile steps.
    var path = location.pathname.toLowerCase();
    var popupAllowed = path.indexOf("/account/") !== 0 || /^\/account\/(login|register|loggedout)\/?$/.test(path);

    function at(list, placement) { return list.filter(function (o) { return o.placement === placement; }); }   // newest first
    function isOpen(o) { return !closed[keyOf(o)]; }

    function el(tag, className) {
        var node = document.createElement(tag);
        if (className) node.className = className;
        return node;
    }

    function safeLink(value) {
        try {
            var url = new URL(value, location.href);
            return /^(https?|mailto|tel):$/.test(url.protocol) ? url : null;
        } catch (e) { return null; }
    }
    function aim(a, url) {
        var outside = /^https?:$/.test(url.protocol) && url.origin !== location.origin;
        a.setAttribute("target", outside ? "_blank" : "_top");
        if (outside) a.setAttribute("rel", "noopener noreferrer");
    }

    // The offer at its size, or smaller (same shape) when the screen is smaller.
    function build(o, maxWidth, maxHeight, onGo) {
        var item = el("div", "nbo-item");
        item.style.width = o.width + "px";
        if (o.image) {
            var fit = function () {
                var scale = Math.min(1, maxWidth() / o.width, maxHeight() / o.height);
                item.style.width = Math.round(o.width * scale) + "px";
                item.style.height = Math.round(o.height * scale) + "px";
            };
            var img = el("img");
            img.src = o.image;
            img.alt = o.title;
            var url = o.link && safeLink(o.link);
            if (url) {
                var a = el("a");
                a.href = url.href;
                a.style.cssText = "display:block;width:100%;height:100%";
                aim(a, url);
                a.addEventListener("click", onGo);
                a.appendChild(img);
                item.appendChild(a);
            } else item.appendChild(img);
            item.fit = fit;
        } else {
            var frame = el("iframe");
            frame.title = o.title;
            // allow-same-origin only lets this script measure the content; without allow-scripts nothing inside can run.
            frame.setAttribute("sandbox", "allow-same-origin allow-popups allow-popups-to-escape-sandbox allow-top-navigation-by-user-activation");
            frame.srcdoc = '<!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width">' +
                "<style>html,body{margin:0;font-family:Arial,sans-serif;overflow-wrap:anywhere}img{max-width:100%}</style>" + o.html +
                '<style>html,body{background:transparent!important}body{width:100%;max-width:100%;box-sizing:border-box}</style>';
            item.fit = function () {
                var w = Math.min(o.width, maxWidth()), h = o.height, doc = frame.contentDocument;
                item.style.width = w + "px";
                item.style.height = Math.min(h, maxHeight()) + "px";
                // On a narrow screen the text wraps and needs more height.
                if (w < o.width && doc && doc.documentElement) h = Math.max(h, doc.documentElement.scrollHeight);
                item.style.height = Math.min(h, maxHeight()) + "px";
            };
            frame.addEventListener("load", function () {
                var doc = frame.contentDocument;
                if (doc) doc.querySelectorAll("a, area").forEach(function (a) {
                    var value = a.getAttribute("href") || a.getAttribute("xlink:href");
                    if (!value) return;
                    var url = safeLink(value);
                    if (!url) { a.removeAttribute("href"); a.removeAttribute("xlink:href"); return; }
                    aim(a, url);
                    a.addEventListener("click", onGo);
                });
                item.fit();
                window.dispatchEvent(new Event("nbo-fit"));
            });
            item.appendChild(frame);
        }
        addEventListener("resize", item.fit);
        return item;
    }

    function closeButton(onClose) {
        var b = el("button", "nbo-close");
        b.type = "button";
        b.setAttribute("aria-label", "Close offer");
        b.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="3.500" stroke-linecap="round" aria-hidden="true"><path d="M4 4l16 16M20 4 4 20"/></svg>';
        b.addEventListener("click", onClose);
        return b;
    }

    function bar(offers, where) {
        var box = el("aside", "nbo-bar nbo-" + where);
        box.setAttribute("aria-label", offers.length > 1 ? "Offers" : "Offer: " + offers[0].title);
        var items = offers.map(function (o) {
            return build(o, function () { return document.documentElement.clientWidth; },
                function () { return Math.min(300, innerHeight * 0.3); }, function () { });
        });
        var slides = offers.length > 1 ? slider(box, items, offers) : null;
        if (!slides) box.appendChild(items[0]);
        var spacer = null;

        function place() {
            if (where !== "bottom" || !box.isConnected) return;
            // Sit above the phone menu, and leave room so the end of the page is not covered.
            var menu = 0;
            document.querySelectorAll(".nb-bottom-nav, .bn").forEach(function (n) {
                var s = getComputedStyle(n);
                if (s.position === "fixed" && s.display !== "none") menu = Math.max(menu, innerHeight - n.getBoundingClientRect().top);
            });
            var root = document.documentElement;
            root.style.setProperty("--nbo-nav", menu + "px");
            root.style.setProperty("--nbo-bottom", box.offsetHeight + "px");
            spacer.style.height = box.offsetHeight + "px";
        }

        box.appendChild(closeButton(function () {
            offers.forEach(remember);
            if (slides) slides.stop();
            box.remove();
            if (spacer) spacer.remove();
            if (where === "bottom") document.body.classList.remove("nbo-has-bottom");
        }));

        if (where === "top") {
            var header = document.querySelector("body > header, .nb-topbar, .topbar");
            if (header) header.parentNode.insertBefore(box, header);
            else document.body.insertBefore(box, document.body.firstChild);
        } else {
            spacer = el("div");
            spacer.setAttribute("aria-hidden", "true");
            document.body.appendChild(spacer);
            document.body.appendChild(box);
            document.body.classList.add("nbo-has-bottom");
            addEventListener("resize", place);
            addEventListener("nbo-fit", place);
        }
        items.forEach(function (item) { item.fit(); });
        place();
    }

    // Several offers in one bar: they slide by themselves every few seconds, and with the left and right buttons.
    // It waits while the mouse or keyboard is on the bar, and stops moving by itself once a button is used.
    function slider(box, items, offers) {
        var SECONDS = 6, now = 0, timer = null, held = false;
        box.classList.add("nbo-many");
        box.setAttribute("role", "region");
        box.setAttribute("aria-roledescription", "carousel");
        var view = el("div", "nbo-view"), track = el("div", "nbo-track"), nav = el("div", "nbo-nav"), dots = el("span", "nbo-dots");

        items.forEach(function (item, i) {
            var slide = el("div", "nbo-slide");
            slide.setAttribute("role", "group");
            slide.setAttribute("aria-roledescription", "slide");
            slide.setAttribute("aria-label", (i + 1) + " of " + items.length + ": " + offers[i].title);
            slide.appendChild(item);
            track.appendChild(slide);
            dots.appendChild(el("i"));
        });
        dots.setAttribute("aria-hidden", "true");
        view.appendChild(track);

        function go(n) {
            now = (n + items.length) % items.length;
            track.style.transform = "translateX(" + (-100 * now) + "%)";
            Array.prototype.forEach.call(track.children, function (slide, i) { slide.inert = i !== now; });
            Array.prototype.forEach.call(dots.children, function (dot, i) { dot.className = i === now ? "on" : ""; });
        }
        function arrow(step, label, path) {
            var b = el("button", "nbo-arrow " + (step < 0 ? "nbo-prev" : "nbo-next"));
            b.type = "button";
            b.setAttribute("aria-label", label);
            b.innerHTML = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="3" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="' + path + '"/></svg>';
            b.addEventListener("click", function () { stop(); go(now + step); });
            return b;
        }
        nav.appendChild(arrow(-1, "Previous offer", "m15 5-7 7 7 7"));
        nav.appendChild(dots);
        nav.appendChild(arrow(1, "Next offer", "m9 5 7 7-7 7"));
        box.appendChild(view);
        box.appendChild(nav);

        function stop() { clearInterval(timer); timer = null; }
        box.addEventListener("mouseenter", function () { held = true; });
        box.addEventListener("mouseleave", function () { held = false; });
        box.addEventListener("focusin", function () { held = true; });
        box.addEventListener("focusout", function () { held = false; });
        if (!matchMedia("(prefers-reduced-motion: reduce)").matches)
            timer = setInterval(function () { if (!held && !document.hidden) go(now + 1); }, SECONDS * 1000);
        go(0);
        return { stop: stop };
    }

    function popup(o) {
        var back = document.activeElement;
        var box = el("div", "nbo-pop");
        box.setAttribute("role", "dialog");
        box.setAttribute("aria-modal", "true");
        box.setAttribute("aria-label", "Offer: " + o.title);
        var item = build(o, function () { return Math.min(800, innerWidth - 44); }, function () { return innerHeight - 70; }, function () { });
        var x = closeButton(close);
        item.insertBefore(x, item.firstChild);
        box.appendChild(item);

        function close() {
            box.remove();
            document.documentElement.classList.remove("nbo-lock");
            document.removeEventListener("keydown", onKey, true);
            if (back && back.focus) back.focus({ preventScroll: true });
        }
        function onKey(e) {
            if (e.key === "Escape") { e.stopPropagation(); close(); }
            else if (e.key === "Tab" && !item.querySelector("iframe")) {
                // Keep keyboard focus in the pop-up: the close button and the offer's link.
                var stops = item.querySelectorAll("button, a[href]"), first = stops[0], end = stops[stops.length - 1];
                if (e.shiftKey && document.activeElement === first) { e.preventDefault(); end.focus(); }
                else if (!e.shiftKey && document.activeElement === end) { e.preventDefault(); first.focus(); }
            }
        }
        box.addEventListener("click", function (e) { if (e.target === box) close(); });
        document.addEventListener("keydown", onKey, true);

        remember(o);                              // once per visit
        document.body.appendChild(box);
        document.documentElement.classList.add("nbo-lock");
        item.fit();
        x.focus({ preventScroll: true });
    }

    function styles() {
        return new Promise(function (done) {
            var link = el("link");
            link.rel = "stylesheet";
            link.href = "/css/neetbee-offers.css?v=3";
            link.onload = link.onerror = done;
            document.head.appendChild(link);
        });
    }

    fetch("/Offers/Active", { credentials: "same-origin", headers: { Accept: "application/json" } })
        .then(function (r) {
            if (!r.ok || (r.headers.get("content-type") || "").indexOf("json") < 0) return [];
            return r.json();
        })
        .then(function (all) {
            var list = all.filter(function (o) { return o.device === "both" || o.device === (isMobile ? "mobile" : "web"); });
            if (!list.length) return;
            styles().then(function () {
                var top = at(list, "top").filter(isOpen), bottom = at(list, "bottom")[0];
                var pop = popupAllowed && at(list, "interstitial").filter(isOpen)[0];
                if (top.length) bar(top, "top");
                if (bottom && isOpen(bottom)) bar([bottom], "bottom");
                if (pop) setTimeout(function () { popup(pop); }, 1500);
            });
        })
        .catch(function () { });    // offline or no offers: the page works as usual
})();
