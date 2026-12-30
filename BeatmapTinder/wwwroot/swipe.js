// Swipes, keys and the timeline of the page. What an action does is decided in Swipe.razor.
const keys = {
    ArrowLeft: 'back', ArrowRight: 'forward', ArrowDown: 'next', ArrowUp: 'previous', ' ': 'pause',
    j: 'exclude', l: 'include', b: 'buildup', d: 'drop', e: 'end', z: 'undo'
};
const flights = { include: [1, 0], exclude: [-1, 0], next: [0, -1], previous: [0, 1] };

export function start(root, page) {
    const listeners = new AbortController();
    const options = { signal: listeners.signal };
    let busy = false, queued = null, seekAt = 0, drag = null, edge = null, wheelAt = 0;

    const getCard = () => root.querySelector('[data-card]');

    async function act(action) {
        // One decision per map: the next one waits until its card is there.
        if (action in flights) {
            if (busy) {
                queued = action;
                return;
            }
            busy = true;
            try {
                await fly(action);
                await page.invokeMethodAsync('Act', action);
            } finally {
                // Still there if there was nothing to go to or the decision could not be saved.
                for (const animation of getCard()?.getAnimations() ?? [])
                    if (animation.id === 'fly') animation.cancel();
                settle();
                busy = false;
            }
            if (queued) {
                const next = queued;
                queued = null;
                act(next);
            }
            return;
        }
        await page.invokeMethodAsync('Act', action);
    }

    function fly(action) {
        const card = getCard();
        if (!card) return;
        const [x, y] = flights[action];
        show(action, 1);
        const animation = card.animate(
            { transform: `translate(${x * 120}%, ${y * 110}%) rotate(${x * 15}deg)`, opacity: 0 },
            { duration: 120, easing: 'ease-in', fill: 'forwards' });
        animation.id = 'fly';
        // Not animation.finished: a hidden tab does not animate, and the key would do nothing.
        return new Promise(done => setTimeout(done, 120));
    }

    function show(action, strength) {
        for (const stamp of root.querySelectorAll('[data-stamp]'))
            stamp.style.opacity = stamp.dataset.stamp === action ? strength : 0;
    }

    function settle() {
        const card = getCard();
        if (card) card.style.transform = '';
        show('', 0);
    }

    root.addEventListener('click', event => {
        const button = event.target.closest('[data-action]');
        if (!button || button.disabled) return;
        // Or the space bar would press it again.
        button.blur();
        act(button.dataset.action);
    }, options);

    document.addEventListener('keydown', event => {
        if (event.ctrlKey || event.altKey || event.metaKey) return;
        // Keys belong to a text field or an open list.
        if (event.target.closest?.('input, textarea, .mud-select, .mud-popover-open') || document.querySelector('.mud-popover-open')) return;
        const action = keys[event.key.length === 1 ? event.key.toLowerCase() : event.key];
        if (!action) return;
        event.preventDefault();
        if (event.repeat) {
            // A held arrow key goes on through the song, but no faster than the player can follow.
            if (action !== 'back' && action !== 'forward' || performance.now() - seekAt < 150) return;
        }
        seekAt = performance.now();
        act(action);
    }, options);

    const at = (track, event) => {
        const box = track.getBoundingClientRect();
        return Math.min(Math.max((event.clientX - box.left) / box.width, 0), 1);
    };

    root.addEventListener('pointerdown', event => {
        if (event.button !== 0) return;
        const track = event.target.closest('[data-track]');
        if (track) {
            const handle = event.target.closest('[data-marker]');
            if (handle) {
                edge = { track, id: handle.dataset.marker, isEnd: handle.dataset.edge === 'end', sending: false };
                track.setPointerCapture(event.pointerId);
            } else {
                page.invokeMethodAsync('SeekTo', at(track, event));
            }
            event.preventDefault();
            return;
        }
        const card = event.target.closest('[data-card]');
        if (card && !busy) {
            drag = { card, x: event.clientX, y: event.clientY };
            card.setPointerCapture(event.pointerId);
        }
    }, options);

    root.addEventListener('pointermove', event => {
        if (edge) {
            edge.at = at(edge.track, event);
            sendEdge(edge);
        }
        if (!drag) return;
        const x = event.clientX - drag.x, y = event.clientY - drag.y;
        drag.card.style.transform = `translate(${x}px, ${y}px) rotate(${x / 25}deg)`;
        show(x > 0 ? 'include' : 'exclude', Math.abs(x) > Math.abs(y) ? Math.min(Math.abs(x) / 120, 1) : 0);
    }, options);

    // One at a time and always the latest, as each one is saved.
    async function sendEdge(moved) {
        if (moved.sending) return;
        moved.sending = true;
        try {
            while (moved.at !== moved.sent) {
                const position = moved.at;
                await page.invokeMethodAsync('MoveMarker', moved.id, moved.isEnd, position);
                moved.sent = position;
            }
        } finally {
            moved.sending = false;
        }
    }

    root.addEventListener('pointerup', event => {
        edge = null;
        if (!drag) return;
        const x = event.clientX - drag.x, y = event.clientY - drag.y;
        drag = null;
        const far = 110;
        if (Math.abs(x) > far && Math.abs(x) > Math.abs(y)) act(x > 0 ? 'include' : 'exclude');
        else if (Math.abs(y) > far) act(y < 0 ? 'next' : 'previous');
        else settle();
    }, options);

    root.addEventListener('pointercancel', () => {
        edge = drag = null;
        settle();
    }, options);

    root.querySelector('[data-stage]').addEventListener('wheel', event => {
        event.preventDefault();
        // One map per turn of the wheel, a touchpad sends many small steps.
        const now = performance.now(), isNew = now - wheelAt > 250;
        wheelAt = now;
        if (isNew && Math.abs(event.deltaY) > 3) act(event.deltaY > 0 ? 'next' : 'previous');
    }, { ...options, passive: false });

    return { dispose: () => listeners.abort() };
}
