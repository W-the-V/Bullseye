// The bow builder's controls. The pictures are in range.js, and the physics on the server.
import { Range } from './range.js';

const $ = window.jQuery;
const parts = JSON.parse(document.getElementById('builder-data').textContent);
const form = document.getElementById('builder-form');
const status = document.getElementById('shot-status');
const drawButton = document.getElementById('draw');
const address = new URL(location.href);
const distances = [18, 50, 70];
let range = null;
let saved = null;
let current = null;
let shots = [];

const price = amount => 'B$' + amount.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const length = centimeters => centimeters < 100 ? `${Math.round(centimeters)} cm` : `${(centimeters / 100).toFixed(1)} m`;
const field = name => form.elements[name];
const find = (kind, id) => parts[kind].find(part => part.id === Number(id));

/** What is chosen for a kind of part: the product and, when it has any, its option. */
function chosen(kind, name) {
    const part = find(kind, field(name).value);
    const option = part?.options.find(o => o.id === Number(field(`${name}-option`)?.value));
    return part && { part, option, price: part.price + (option?.extra ?? 0), stock: option ? option.stock : part.stock };
}

function fillOptions(kind, name) {
    const select = field(`${name}-option`);
    const { options } = find(kind, field(name).value) ?? { options: [] };
    const wanted = Number(address.searchParams.get(`${name}-option`) ?? (name === 'arrow' ? parts.start.arrowOption : null));
    $(select).empty().append(options.map(option => $('<option>', { value: option.id, disabled: option.stock === 0 })
        .text(option.name + (option.extra > 0 ? ` (+${price(option.extra)})` : '') + (option.stock === 0 ? ', out of stock' : ''))));
    const start = options.find(o => o.id === wanted && o.stock > 0) ?? options.find(o => o.stock > 0);
    if (start) { select.value = start.id; }
    select.closest('div').hidden = options.length === 0;
}

function setup() {
    const bow = chosen('bows', 'bow');
    const arrow = chosen('arrows', 'arrow');
    const extras = [['sights', 'sight'], ['stabilizers', 'stabilizer']].map(([kind, name]) => chosen(kind, name)).filter(Boolean);
    return { bow, arrow, extras, items: [bow, arrow, ...extras], draw: Math.min(Number(field('draw-length').value), bow.part.maxDraw) };
}

function flightUrl({ bow, arrow, draw }, distance, pull) {
    const query = new URLSearchParams({ bow: bow.part.id, arrow: arrow.part.id, draw, distance, pull });
    if (bow.option) { query.set('bowOption', bow.option.id); }
    if (arrow.option) { query.set('arrowOption', arrow.option.id); }
    return `/bow-builder/flight?${query}`;
}

async function fly(pull, signal) {
    const response = await fetch(flightUrl(setup(), Number(field('distance').value), pull.toFixed(3)), { signal });
    if (!response.ok) {
        throw new Error(response.status === 429 ? 'That was a lot of shots at once. Wait a minute, then go on.' : 'The shot could not be calculated. Try again.');
    }
    return response.json();
}

let request;
async function update() {
    const now = setup();
    document.getElementById('draw-length-value').textContent = `${now.draw} in`;
    document.getElementById('draw-length-note').textContent =
        now.draw < Number(field('draw-length').value) ? `This bow is made for draws up to ${now.bow.part.maxDraw} inches.` : '';
    document.getElementById('total').textContent = price(now.items.reduce((sum, item) => sum + item.price, 0));
    const missing = now.items.filter(item => item.stock === 0).map(item => item.part.name);
    form.querySelector('[data-buy]').disabled = missing.length > 0;
    document.getElementById('stock-note').textContent = missing.length ? `Out of stock: ${missing.join(', ')}` : '';
    range?.setSetup({
        bow: now.bow.part.model, arrow: now.arrow.part.model, drawLength: now.draw,
        hasSight: Boolean(field('sight').value), hasStabilizer: Boolean(field('stabilizer').value),
    });
    remember(now);

    request?.abort();
    request = new AbortController();
    try {
        const flight = await fly(1, request.signal);
        current = { name: now.bow.part.name, detail: [now.bow.option?.name, now.arrow.part.name].filter(Boolean).join(', '), total: now.items.reduce((sum, item) => sum + item.price, 0), flight };
        showNumbers();
        $('#warnings').empty().append(flight.warnings.map(text => $('<li>').text(text))).prop('hidden', flight.warnings.length === 0);
    } catch (error) {
        if (error.name !== 'AbortError') { status.textContent = error.message; }
    }
}

/** Keeps the choices in the address, so the setup can be shared or come back to. */
function remember({ bow, arrow }) {
    const query = new URLSearchParams({ bow: bow.part.id, arrow: arrow.part.id });
    if (bow.option) { query.set('bow-option', bow.option.id); }
    if (arrow.option) { query.set('arrow-option', arrow.option.id); }
    for (const name of ['sight', 'stabilizer']) { if (field(name).value) { query.set(name, field(name).value); } }
    query.set('draw-length', field('draw-length').value);
    query.set('distance', field('distance').value);
    history.replaceState(null, '', `?${query}`);
}

function showNumbers() {
    const columns = [current, saved].filter(Boolean);
    const row = (label, value) => $('<tr>').append($('<th scope="row">').text(label), columns.map(column => $('<td>').text(value(column))));
    $('#numbers thead').empty().append($('<tr>').append($('<td>'), columns.map((column, i) =>
        $('<th scope="col">').append($('<span>').text(i ? 'Saved: ' + column.name : column.name), $('<small>').text(column.detail)))));
    $('#numbers tbody').empty().append(
        row('Arrow speed', c => `${Math.round(c.flight.feetPerSecond)} fps (${Math.round(c.flight.metersPerSecond)} m/s)`),
        row('Energy', c => `${c.flight.joules.toFixed(0)} J`),
        distances.map((distance, i) => row(`Drop at ${distance} m`, c => `${length(c.flight.drops[i].centimeters)} in ${c.flight.drops[i].seconds.toFixed(2)} s`)),
        row('Price', c => price(c.total)));
}

function showShots() {
    const points = score => score === 'M' ? 0 : score === 'X' ? 10 : Number(score);
    $('#shots').empty().append(shots.map(shot => $('<li>', { 'data-score': points(shot) }).text(shot)));
    $('#clear-shots').prop('hidden', shots.length === 0);
    $('#shot-total').text(shots.length ? `${shots.reduce((sum, shot) => sum + points(shot), 0)} of ${shots.length * 10}` : '');
}

function landed({ score, x, y, fellAt }) {
    shots = [...shots, score].slice(-6);
    showShots();
    const [down, aside] = [Math.round(Math.abs(y) * 100), Math.round(Math.abs(x) * 100)];
    const where = [down > 1 ? `${down} cm ${y < 0 ? 'low' : 'high'}` : '', aside > 1 ? `${aside} cm ${x < 0 ? 'left' : 'right'}` : ''].filter(Boolean).join(', ');
    status.textContent = fellAt !== null ? `It fell to the ground after ${Math.round(fellAt)} meters. Pull further back.`
        : score === 'M' ? `Missed: ${where}.`
        : `${score === 'X' ? 'X, the very center' : `${score} ${score === '1' ? 'point' : 'points'}`}${where ? `, ${where}` : ''}.`;
}

// ---- Controls ----
for (const name of ['bow', 'arrow', 'sight', 'stabilizer', 'draw-length', 'distance']) {
    const value = address.searchParams.get(name);
    const input = value && (field(name) instanceof RadioNodeList
        ? form.querySelector(`input[name="${name}"][value="${CSS.escape(value)}"]`) : field(name));
    if (!input) { continue; }
    if (input.type === 'radio') { input.checked = true; } else if (input.tagName !== 'SELECT' || [...input.options].some(o => o.value === value)) { input.value = value; }
}
for (const [kind, name] of [['bows', 'bow'], ['arrows', 'arrow'], ['sights', 'sight'], ['stabilizers', 'stabilizer']]) { fillOptions(kind, name); }

form.addEventListener('change', event => {
    const { name } = event.target;
    const kinds = { bow: 'bows', arrow: 'arrows', sight: 'sights', stabilizer: 'stabilizers' };
    if (kinds[name]) { fillOptions(kinds[name], name); }
    if (name === 'distance') {
        range?.setDistance(Number(event.target.value));
        shots = [];
        showShots();
    }
    whenIdle(update);
});
field('draw-length').addEventListener('input', event => {
    document.getElementById('draw-length-value').textContent = `${event.target.value} in`;
});

/** The bow cannot be swapped while an arrow is in the air. */
let waiting = null;
function whenIdle(action) {
    if (!range || range.isIdle) { action(); } else { waiting = action; }
}

form.addEventListener('submit', () => {
    $(form).find('[data-item]').remove();
    for (const { part, option } of setup().items) {
        $('<input>', { type: 'hidden', name: `items[${part.id}]`, value: option?.id ?? '', 'data-item': '' }).appendTo(form);
    }
});

document.getElementById('save').addEventListener('click', () => {
    saved = current;
    if (saved) {
        showNumbers();
        status.textContent = 'Saved. Change something and compare the numbers.';
    }
});
document.getElementById('clear-shots').addEventListener('click', () => {
    whenIdle(() => {
        range?.clearArrows();
        shots = [];
        showShots();
    });
});

try {
    const canvas = document.getElementById('stage');
    range = new Range(canvas, async pull => {
        try {
            return await fly(pull);
        } catch (error) {
            status.textContent = error instanceof TypeError ? 'No connection. Try again.' : error.message;
            return null;
        }
    }, {
        pull: share => { drawButton.style.setProperty('--pull', share); },
        landed,
        ready: () => { waiting?.(); waiting = null; },
    });
    range.setDistance(Number(field('distance').value));
    const start = event => {
        if (event.type === 'keydown' && (event.repeat || ![' ', 'Enter'].includes(event.key))) { return; }
        if (event.type === 'pointerdown') { drawButton.setPointerCapture(event.pointerId); }
        event.preventDefault();
        drawButton.focus();
        if (range.startDraw()) { status.textContent = 'Watch the green ring, and let go when it is in the middle.'; }
    };
    drawButton.addEventListener('pointerdown', start);
    drawButton.addEventListener('keydown', start);
    drawButton.addEventListener('pointerup', () => range.release());
    drawButton.addEventListener('keyup', event => { if ([' ', 'Enter'].includes(event.key)) { range.release(); } });
    for (const type of ['pointercancel', 'blur']) { drawButton.addEventListener(type, () => range.letDown()); }
    drawButton.addEventListener('contextmenu', event => event.preventDefault()); // A long press on a phone.
    canvas.addEventListener('keydown', event => {
        const step = { ArrowLeft: [-.12], ArrowRight: [.12], ArrowUp: [0, .1], ArrowDown: [0, -.1], '+': [0, 0, .85], '-': [0, 0, 1.18] }[event.key];
        if (step) { event.preventDefault(); range.turn(...step); }
    });
    for (const button of document.querySelectorAll('[data-view]')) {
        button.addEventListener('click', () => range.view(button.dataset.view));
    }
    canvas.addEventListener('webglcontextlost', () => { status.textContent = 'The 3D view stopped. Reload the page to bring it back.'; });
} catch {
    // No WebGL. Choosing, comparing and buying work without the picture.
    range = null;
    document.getElementById('builder').classList.add('no-3d');
}
update();
