/* The builder's elements and icons. Whatever a person or a gym typed only ever becomes a text node. */

const ICONS = {
    back: 'M15 5l-7 7 7 7', down: 'M6 9l6 6 6-6', up: 'M12 19V5M6 11l6-6 6 6', x: 'M6 6l12 12M18 6L6 18', plus: 'M12 5v14M5 12h14',
    undo: 'M8 5L4 9l4 4M4 9h10a6 6 0 010 12h-3', redo: 'M16 5l4 4-4 4M20 9H10a6 6 0 000 12h3', dots: 'M5 12h.01M12 12h.01M19 12h.01',
    move: 'M12 3v18M3 12h18M12 3L9 6M12 3l3 3M12 21l-3-3M12 21l3-3M3 12l3-3M3 12l3 3M21 12l-3-3M21 12l-3 3',
    outline: 'M4 4h16v11l-5 5H4z', wall: 'M4 18l6-8 5 4 5-9', section: 'M5 6l9-2 6 7-4 8-10 1z', label: 'M5 6h14M12 6v13M9 19h6',
    floors: 'M12 4l9 4.5-9 4.5-9-4.5zM3 14l9 4.5 9-4.5', list: 'M9 6h11M9 12h11M9 18h11M4 6h.01M4 12h.01M4 18h.01',
    magnet: 'M6 4v8a6 6 0 0012 0V4M6 8h4M14 8h4M10 4v8a2 2 0 004 0V4M6 4h4M14 4h4', pen: 'M4 20l1-4L16 5l3 3L8 19z',
    image: 'M4 5h16v14H4zM4 16l5-5 5 5 3-3 3 3', clock: 'M12 7v5l3 2M12 3a9 9 0 100 18 9 9 0 000-18z',
    climbing: 'M4 19L8 5h8l4 14zM7 12l10-3', mats: 'M3 7h18v10H3zM9 7v10M15 7v10', stairs: 'M4 20h4v-4h4v-4h4V8h4V4',
    bin: 'M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13', map: 'M4 6l5-2 6 2 5-2v14l-5 2-6-2-5 2zM9 4v14M15 6v14',
};

/* props: attributes, left out when false or null; `tap` is the click handler. */
export function el(tag, { tap, ...props } = {}, ...children) {
    const node = document.createElement(tag);
    for (const [name, value] of Object.entries(props)) {
        if (value !== false && value !== null && value !== undefined) {
            node.setAttribute(name, value === true ? '' : value);
        }
    }
    if (tap) {
        node.addEventListener('click', tap);
    }
    node.append(...children.filter(child => child !== null && child !== false && child !== undefined));
    return node;
}

export function icon(name, size = 22) {
    const make = tag => document.createElementNS('http://www.w3.org/2000/svg', tag);
    const svg = make('svg');
    const path = make('path');
    const drawn = {
        viewBox: '0 0 24 24', width: size, height: size, fill: 'none', stroke: 'currentColor', 'stroke-linecap': 'round',
        'stroke-linejoin': 'round', 'stroke-width': name === 'dots' || name === 'wall' ? 3.2 : 2, 'aria-hidden': 'true',
    };
    Object.entries(drawn).forEach(([key, value]) => svg.setAttribute(key, value));
    path.setAttribute('d', ICONS[name]);
    svg.append(path);
    return svg;
}

/* A button of the builder. key: what keeps the focus on it when the bars are made anew. */
export const button = (key, props, ...children) => el('button', { type: 'button', 'data-key': key, ...props }, ...children);

export const iconButton = (key, name, label, props) => button(key, { class: 'gb-b gb-sq', 'aria-label': label, ...props }, icon(name));

/* Puts the children in place of the host's, and the focus back on the button of the same key. */
export function fill(host, ...children) {
    const had = host.contains(document.activeElement) ? document.activeElement.dataset.key : null;
    host.replaceChildren(...children.filter(Boolean));
    if (had) {
        host.querySelector(`[data-key="${had}"]`)?.focus({ preventScroll: true });
    }
}
