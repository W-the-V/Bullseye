// Progressive enhancement only: every form on the site also works as a normal page request.
$(function () {
    'use strict';

    $('html').addClass('js');

    function toast(message, isError, link) {
        const $toast = $('<div class="toast" role="status"><div class="d-flex"><div class="toast-body"></div>' +
            '<button type="button" class="btn-close me-2 m-auto" data-bs-dismiss="toast" aria-label="Close"></button></div></div>');
        $toast.find('.toast-body').text(message); // .text(), never .html(): messages contain product names.
        if (link) { $toast.find('.toast-body').append(' ', $('<a>', { href: link.url, text: link.text })); }
        $toast.toggleClass('toast-error', Boolean(isError)).appendTo('#toasts');
        $toast.on('hidden.bs.toast', () => $toast.remove());
        bootstrap.Toast.getOrCreateInstance($toast[0], { delay: 4000 }).show();
    }

    function failureMessage(xhr) {
        return xhr.status === 429 ? 'That was a lot of changes at once. Wait a minute, then try again.'
            : xhr.status === 401 ? 'You have been signed out. Sign in and try again.'
            : 'That did not work. Reload the page and try again.';
    }

    // ---- Cart ----
    // One request at a time. In parallel, a visitor's first two adds would each start a cart, and a
    // quantity change could race the removal of the same line.
    let cartQueue = $.Deferred().resolve().promise();
    function postToCart(form) {
        const url = form.action;
        const data = $(form).serialize();
        const request = cartQueue.then(() => $.post(url, data));
        cartQueue = request.then(null, () => $.Deferred().resolve());
        return request;
    }

    $(document).on('submit', '[data-add-to-cart]', function (event) {
        event.preventDefault();
        const $button = $(this).find('button[type=submit]').prop('disabled', true);
        postToCart(this)
            .done(result => {
                $('[data-cart-count]').text(result.count);
                toast(result.message, !result.succeeded, result.succeeded && { url: '/cart', text: 'View cart' });
            })
            .fail(xhr => toast(failureMessage(xhr), true))
            .always(() => $button.prop('disabled', false));
    });

    $(document).on('change', '[data-cart-form] input[name=quantity]', function () {
        if (this.reportValidity()) {
            $(this).closest('form').trigger('submit');
        }
    });

    $(document).on('submit', '[data-cart-form]', function (event) {
        event.preventDefault();
        const $cart = $('#cart-contents').attr('aria-busy', 'true');
        const $quantity = $(this).find('input[name=quantity]');
        const focusName = $quantity.attr('aria-label') || $(this).find('input[name=code]').attr('aria-label');
        postToCart(this)
            .done(html => {
                $cart.html(html);
                $('#main > .notice').remove(); // About what was there before.
                $('[data-cart-count]').text($cart.find('[data-item-count]').data('item-count'));
                // The fragment was replaced, so put keyboard focus back where it was.
                const $next = focusName ? $cart.find('input').filter((_, el) => $(el).attr('aria-label') === focusName) : $();
                ($next.length ? $next : $('#main')).trigger('focus');
            })
            .fail(xhr => {
                $quantity.each((_, input) => { input.value = input.defaultValue; }); // What the server still has.
                toast(failureMessage(xhr), true);
            })
            .always(() => $cart.removeAttr('aria-busy'));
    });

    // A link to a section, such as #reviews, scrolls past the message at the top of the page.
    if (location.hash) {
        $('#main > .notice').each((_, notice) => toast($(notice).text().trim(), $(notice).is('.notice-problem')));
    }

    // ---- Reviews ----
    $(document).on('submit', '[data-vote]', function (event) {
        const pressed = event.originalEvent.submitter;
        event.preventDefault();
        const $buttons = $(this).find('button');
        const data = $(this).serializeArray().concat({ name: 'choice', value: pressed.value });
        $buttons.prop('disabled', true);
        $.post(this.action, data)
            .done(votes => $buttons.each(function () {
                const choice = this.dataset.choice;
                const isMine = votes.mine === choice;
                $(this).attr('aria-pressed', isMine).val(isMine ? 'None' : choice)
                    .find('[data-votes]').text(choice === 'Up' ? votes.up : votes.down);
            }))
            .fail(xhr => toast(failureMessage(xhr), true))
            .always(() => { $buttons.prop('disabled', false); pressed.focus(); });
    });

    let reviewRequest;
    function loadReviews(page, done) {
        const $list = $('#review-list').attr('aria-busy', 'true');
        const stars = $('#review-stars').val();
        const query = $.param($.extend({ reviews: $('#review-sort').val(), rp: page }, stars ? { stars } : {}));
        if (reviewRequest) { reviewRequest.abort(); } // Only the latest choice may fill the list.
        const request = reviewRequest = $.get($list.data('url'), query)
            .done(html => {
                $list.html(html);
                // Keeps the choice after a reload or when coming back to the page.
                history.replaceState(null, '', `${location.pathname}?${query}#reviews`);
                if (done) { done(); }
            })
            .fail(xhr => { if (xhr.statusText !== 'abort') { toast(failureMessage(xhr), true); } })
            .always(() => { if (request === reviewRequest) { $list.removeAttr('aria-busy'); } });
    }

    $('[data-review-sort]').on('change', () => loadReviews(1))
        .on('submit', event => { event.preventDefault(); loadReviews(1); });

    $(document).on('click', '[data-stars]', function (event) {
        if (event.ctrlKey || event.metaKey || event.shiftKey) { return; }
        event.preventDefault();
        $('#review-stars').val($(this).data('stars'));
        loadReviews(1);
    });

    $(document).on('click', '#review-list [data-page]', function (event) {
        if (event.ctrlKey || event.metaKey || event.shiftKey) { return; }
        event.preventDefault();
        loadReviews($(this).data('page'), () => {
            $('#reviews')[0].scrollIntoView();
            $('#review-list').attr('tabindex', -1).trigger('focus', { preventScroll: true });
        });
    });

    // ---- Product page ----
    $('[data-option-price]').each(function () {
        const $price = $($(this).data('option-price'));
        const $stock = $($(this).data('option-stock'));
        const before = { price: $price.html(), stock: $stock.text() };
        $(this).on('change', function () {
            const option = this.selectedOptions[0].dataset;
            if (!option.price) {
                $price.html(before.price); // Our own markup, from when the page loaded.
                $stock.text(before.stock);
                return;
            }
            $price.find('[data-price-from]').remove();
            $price.find('[data-price-now]').text(option.price);
            $price.find('[data-price-was]').text(option.was);
            $stock.text(option.stock <= 5 ? `Only ${option.stock} left` : 'In stock');
            $('#quantity').attr('max', Math.min($('#quantity').data('limit'), option.stock));
        }).trigger('change');
    });

    $('[data-only-differences]').on('change', function () {
        $('.compare-table tbody tr').each((_, row) => {
            const values = $(row).find('td').map((_, cell) => $(cell).text().trim().replace(/\s+/g, ' ')).get();
            $(row).toggle(!this.checked || new Set(values).size > 1);
        });
    });

    $(document).on('click', '[data-thumb]', function (event) {
        if (event.ctrlKey || event.metaKey || event.shiftKey) { return; }
        event.preventDefault();
        $('#main-image').attr({ src: $(this).attr('href'), alt: $(this).find('img').attr('alt') });
        $('[data-thumb]').removeAttr('aria-current');
        $(this).attr('aria-current', 'true');
    });

    // Opens a review photo over the page. Without <dialog>, the link opens it on its own.
    $(document).on('click', '[data-photo]', function (event) {
        if (event.ctrlKey || event.metaKey || event.shiftKey || !window.HTMLDialogElement) { return; }
        event.preventDefault();
        const $dialog = $('<dialog class="photo-dialog" aria-label="Photo">').append(
            $('<img>', { src: this.href, alt: $(this).find('img').attr('alt') }),
            $('<form method="dialog">').append('<button class="btn btn-light" type="submit">Close</button>'));
        $dialog.appendTo('body')
            .on('close', () => $dialog.remove())
            .on('click', e => { if (e.target === $dialog[0]) { $dialog[0].close(); } });
        $dialog[0].showModal();
    });

    $(document).on('submit', '[data-wish]', function (event) {
        event.preventDefault();
        const $button = $(this).find('button').prop('disabled', true);
        const productId = $(this).find('[name=productId]').val();
        $.post(this.action, $(this).serialize())
            .done(result => {
                toast(result.message);
                // The same product can be on the page more than once.
                $('[data-wish]').filter((_, form) => $(form).find('[name=productId]').val() === productId).each(function () {
                    this.action = `/wishlist/${result.isListed ? 'remove' : 'add'}`;
                    const $same = $(this).find('button').attr('aria-pressed', result.isListed);
                    $same.attr('aria-label', $same.attr('aria-label').replace(/^(Add|Remove) (.*) (to|from) your wish list$/,
                        (_, _action, name) => result.isListed ? `Remove ${name} from your wish list` : `Add ${name} to your wish list`));
                    $same.find('i').toggleClass('bi-heart', !result.isListed).toggleClass('bi-heart-fill', result.isListed);
                });
            })
            .fail(xhr => {
                if (xhr.status === 401) {
                    location.href = `/account/login?returnUrl=${encodeURIComponent(location.pathname + location.search)}`;
                } else {
                    toast(failureMessage(xhr), true);
                }
            })
            .always(() => $button.prop('disabled', false));
    });

    $(document).on('submit', '[data-compare], [data-compare-clear]', function (event) {
        event.preventDefault();
        const $button = $(this).find('button').prop('disabled', true);
        $.post(this.action, $(this).serialize())
            .done(html => {
                const $bar = $('#compare-bar').html(html);
                const compared = $bar.find('[data-compared]').map((_, image) => String($(image).data('compared'))).get();
                $('[data-compare]').each(function () {
                    const listed = compared.includes($(this).find('[name=productId]').val());
                    this.action = `/compare/${listed ? 'remove' : 'add'}`;
                    const $toggle = $(this).find('button');
                    $toggle.attr({ 'aria-pressed': listed, 'aria-label': `${listed ? 'Stop comparing' : 'Compare'} ${$toggle.data('name')}` });
                });
            })
            .fail(xhr => toast(xhr.status === 409 ? xhr.responseText : failureMessage(xhr), true))
            .always(() => $button.prop('disabled', false));
    });

    // ---- Score tracker ----
    // The server only knows the date in UTC.
    $('[data-today]').val((_, value) => {
        const now = new Date();
        return value && [now.getFullYear(), now.getMonth() + 1, now.getDate()].map(n => String(n).padStart(2, '0')).join('-');
    });

    $('[data-end]').each(function () {
        const $form = $(this);
        const $scores = $form.find('[name^=scores]');
        const $positions = $form.find('[name^=positions]');
        const $target = $('[data-target]').addClass('is-active');

        function mark() {
            $target.find('.hit').remove();
            $positions.each((_, input) => {
                if (input.value) {
                    const [x, y] = input.value.split(',').map(Number);
                    const hit = document.createElementNS('http://www.w3.org/2000/svg', 'circle');
                    for (const [name, value] of Object.entries({ class: 'hit', r: 3, cx: x * 100, cy: -y * 100 })) { hit.setAttribute(name, value); }
                    $target[0].append(hit);
                }
            });
        }

        $target.on('click', event => {
            const next = $scores.toArray().findIndex(input => input.value === '');
            if (next < 0) { toast('Every arrow has a score. Clear them to start the end again.'); return; }
            const spot = new DOMPoint(event.clientX, event.clientY).matrixTransform($target[0].getScreenCTM().inverse());
            const [x, y] = [spot.x / 100, -spot.y / 100];
            const distance = Math.hypot(x, y);
            $positions[next].value = `${x.toFixed(4)},${y.toFixed(4)}`;
            $scores[next].value = distance > 1 ? 'M' : distance <= .05 ? 'X' : Math.min(10, 10 - Math.floor(distance * 10 - 1e-9));
            mark();
        });

        // A score typed by hand has no position.
        $scores.on('input', function () { $positions[$scores.index(this)].value = ''; mark(); });
        $form.find('[data-clear-end]').on('click', () => { $scores.add($positions).val(''); mark(); $scores[0].focus(); });
    });

    // ---- Search suggestions ----
    $('[data-suggest-url]').each(function () {
        const $input = $(this);
        const $list = $input.siblings('.suggestions');
        let timer;
        let request;

        function close() {
            // Also stops a search that has not answered yet, which would open the list again.
            clearTimeout(timer);
            if (request) { request.abort(); }
            $list.prop('hidden', true).empty();
        }

        $input.on('input', function () {
            clearTimeout(timer);
            if (request) { request.abort(); }
            const term = this.value.trim();
            if (term.length < 2) { close(); return; }
            timer = setTimeout(() => {
                request = $.getJSON($input.data('suggest-url'), { q: term }).done(products => {
                    $list.empty().prop('hidden', products.length === 0);
                    products.forEach(product => $('<a>', { href: product.url }).append(
                        $('<img>', { src: product.imageUrl, alt: '', width: 40, height: 40 }),
                        $('<span>').text(product.name),
                        $('<span>', { class: 'suggestion-price' }).text(product.price)).appendTo($list));
                    if (products.length) {
                        $('<a>', { class: 'suggestions-all', href: `/shop?${$.param({ q: term })}`, text: 'See all results' }).appendTo($list);
                    }
                });
            }, 200);
        });

        $input.closest('form')
            .on('keydown', event => {
                if (event.key === 'Escape') { close(); $input.trigger('focus'); }
                const step = { ArrowDown: 1, ArrowUp: -1 }[event.key];
                const stops = [$input[0], ...$list.find('a')];
                if (step && stops.length > 1) {
                    event.preventDefault();
                    stops[(stops.indexOf(document.activeElement) + step + stops.length) % stops.length].focus();
                }
            })
            .on('focusout', event => { if (!event.currentTarget.contains(event.relatedTarget)) { close(); } });
    });

    // ---- Forms ----
    $('[data-filters] select, [data-filters] [type=checkbox]').on('change', function () {
        $(this).closest('form').trigger('submit');
    });

    // Leave empty filters out of the address.
    $('[data-filters]').on('submit', function () {
        $(this).find('input, select').filter((_, el) => el.value === '').prop('disabled', true);
    });

    $(document).on('submit', 'form[data-confirm]', function (event) {
        const question = $(this).data('confirm');
        if (question && !window.confirm(question)) { event.preventDefault(); }
    });

    $('[data-submit-once]').on('submit', function (event) {
        // After the browser has read the form: a disabled button would not send its value. By then it is also
        // known whether the form was held back, by a wrong field or by the answer to data-confirm.
        setTimeout(() => {
            if (!event.isDefaultPrevented() && !(event.originalEvent && event.originalEvent.defaultPrevented)) {
                $(this).find('button[type=submit]').prop('disabled', true);
            }
        });
    });

    // The server checks this too, but only after a long upload.
    $('input[type=file][data-max-bytes]').on('change', function () {
        const limit = $(this).data('max-bytes');
        const problem = this.files.length > $(this).data('max-files') ? `Choose at most ${$(this).data('max-files')} photos.`
            : Array.from(this.files).some(file => file.size > limit) ? `A photo can be at most ${Math.floor(limit / 1024 / 1024)} MB.` : '';
        if (problem) {
            this.value = '';
            toast(problem, true);
        }
    });

    $('[data-local-time]').text(function () {
        return new Date(this.dateTime).toLocaleString('en-US', $(this).data('local-time') === 'date'
            ? { month: 'long', day: 'numeric', year: 'numeric' }
            : { month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' });
    });

    $('[data-refund]').on('change', function () {
        const total = $(this).find('[data-unit]').toArray().reduce((sum, choice) => sum + choice.value * choice.dataset.unit, 0);
        $(this).find('[data-refund-total]').text('B$' + total.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 }));
    }).trigger('change');

    $(document).on('click', '[data-copy]', function () {
        if (!navigator.clipboard) { toast('This browser cannot copy here. Select the code instead.', true); return; }
        navigator.clipboard.writeText($(this).data('copy')).then(() => toast('Copied.'), () => toast('Could not copy. Select the code instead.', true));
    });

    // On a phone the account menu is a strip that scrolls sideways.
    $('.account-nav a[aria-current]').each((_, link) => {
        const strip = $(link).closest('.account-nav')[0];
        strip.scrollLeft = link.offsetLeft - strip.offsetLeft - 16;
    });

    // Coming back with the Back button can restore the page with controls still disabled.
    $(window).on('pageshow', event => {
        if (event.originalEvent.persisted) {
            $('[data-submit-once] button, [data-filters] :input').prop('disabled', false);
        }
    });

    $('[data-print]').on('click', () => window.print());

    // Only the fields that belong to the choice. Without this script, all of them show.
    $('[data-shows]').on('change', function () {
        const kind = $(this).data('shows');
        $(`[data-${kind}]`).each((_, part) => $(part).toggle($(part).data(kind).split(' ').includes(this.value)));
    }).trigger('change');

    $('[data-image-preview]').on('change', function () {
        $($(this).data('image-preview')).attr('src', this.value || '/images/favicon.svg');
    });

    // ---- Passwords ----
    $('[data-toggle-password]').on('click', function () {
        const $field = $($(this).data('toggle-password'));
        const show = $field.attr('type') === 'password';
        $field.attr('type', show ? 'text' : 'password');
        $(this).attr({ 'aria-pressed': show, 'aria-label': show ? 'Hide password' : 'Show password' })
            .find('i').toggleClass('bi-eye', !show).toggleClass('bi-eye-slash', show);
    });

    // A rough guide for the visitor. The real rules are enforced on the server.
    $('[data-strength]').on('input', function () {
        const value = this.value;
        const variety = new Set(value.toLowerCase()).size;
        let score = 0;
        if (value.length > 0) { score = 1; }
        if (value.length >= 12 && variety >= 5) { score = 2; }
        if (value.length >= 15 && variety >= 8) { score = 3; }
        if (value.length >= 20 && variety >= 10) { score = 4; }
        const $group = $(this).closest('.mb-3');
        $group.find('.strength').prop('hidden', score === 0).attr('data-score', score);
        $group.find('[data-strength-text]').text([
            'At least 12 characters. A few unrelated words work well.',
            value.length < 12 ? `${12 - value.length} more to go` : 'Too repetitive',
            'Acceptable. Longer is better.', 'Good', 'Strong'][score]);
    });

    // ---- Bow size calculator ----
    $('#fit-form').on('submit', function (event) {
        event.preventDefault();
        const span = parseFloat($('#span').val());
        const valid = span >= 45 && span <= 90;
        $('#fit-error').text(valid ? '' : 'Enter a span between 45 and 90 inches.');
        if (!valid) { return; }
        const draw = Math.round(span / 2.5 * 2) / 2;
        const bow = draw < 24 ? '62 in or shorter' : draw < 26 ? '64 in' : draw < 28 ? '66 in' : draw < 30 ? '68 in' : '70 in';
        $('#fit-draw').text(`${draw} in`);
        $('#fit-bow').text(bow);
        $('#fit-arrow').text(`${draw + 1} to ${draw + 2} in`);
    });
});
