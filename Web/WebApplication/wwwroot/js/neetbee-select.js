/* NEET BEE custom dropdown. Replaces a native select with a styled list and keeps the select in the form. */
(function () {
    var openList = null;

    function enhance(select) {
        if (select.dataset.nbEnhanced === '1') return;
        select.dataset.nbEnhanced = '1';
        select.removeAttribute('required');

        var host = select.parentNode;
        host.classList.add('nb-host');

        var wrap = document.createElement('div');
        wrap.className = 'nb-select';
        host.insertBefore(wrap, select);
        wrap.appendChild(select);
        select.classList.add('nb-native');
        select.tabIndex = -1;
        select.setAttribute('aria-hidden', 'true');

        var btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'nb-select-btn';
        btn.setAttribute('aria-haspopup', 'listbox');
        btn.setAttribute('aria-expanded', 'false');
        btn.innerHTML = '<span class="nb-select-label"></span>' +
            '<svg viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d="M6 9l6 6 6-6"/></svg>';

        var list = document.createElement('ul');
        list.className = 'nb-select-list';
        list.setAttribute('role', 'listbox');
        list.hidden = true;

        Array.prototype.forEach.call(select.options, function (option) {
            var li = document.createElement('li');
            li.setAttribute('role', 'option');
            li.dataset.value = option.value;
            li.textContent = option.textContent;
            if (option.disabled) li.classList.add('is-disabled');
            li.addEventListener('click', function () {
                if (option.disabled) return;
                select.value = option.value;
                select.dispatchEvent(new Event('change', { bubbles: true }));
                close();
                btn.focus();
            });
            list.appendChild(li);
        });

        wrap.appendChild(btn);
        wrap.appendChild(list);

        function sync() {
            var current = select.options[select.selectedIndex];
            btn.querySelector('.nb-select-label').textContent = current ? current.textContent : '';
            Array.prototype.forEach.call(list.children, function (li) {
                li.classList.toggle('is-selected', li.dataset.value === select.value);
            });
        }

        function close() {
            list.hidden = true;
            btn.setAttribute('aria-expanded', 'false');
            wrap.classList.remove('is-open');
            if (openList === api) openList = null;
        }

        function open() {
            if (openList && openList !== api) openList.close();
            list.hidden = false;
            btn.setAttribute('aria-expanded', 'true');
            wrap.classList.add('is-open');
            openList = api;
            var selected = list.querySelector('.is-selected');
            if (selected) selected.scrollIntoView({ block: 'nearest' });
        }

        var api = { close: close, wrap: wrap };

        btn.addEventListener('click', function () {
            if (list.hidden) open(); else close();
        });

        btn.addEventListener('keydown', function (e) {
            if (e.key === 'Escape') { close(); return; }
            if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return;
            e.preventDefault();
            var step = e.key === 'ArrowDown' ? 1 : -1;
            var next = select.selectedIndex;
            do { next += step; }
            while (next >= 0 && next < select.options.length && select.options[next].disabled);
            if (next >= 0 && next < select.options.length) {
                select.selectedIndex = next;
                select.dispatchEvent(new Event('change', { bubbles: true }));
            }
        });

        select.addEventListener('change', sync);
        if (select.form) {
            select.form.addEventListener('reset', function () { setTimeout(sync, 0); });
        }
        select._nbSync = sync;
        sync();
    }

    document.addEventListener('click', function (e) {
        if (openList && !openList.wrap.contains(e.target)) openList.close();
    });

    window.NeetBeeSelect = {
        enhance: function (selects) {
            Array.prototype.forEach.call(selects, enhance);
        }
    };
})();
