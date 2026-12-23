/*
 * Keeps what somebody enters in a form before its page is live. The form arrives as finished HTML and can be typed into
 * at once, but the live page then puts new, empty fields in its place, and goes on loading for a moment after that (it
 * suggests a name, takes back a kept copy).
 *
 * A part of a form asks for it with data-bw-carry="<name>", and says with data-bw-carry-ready that it has loaded. Until
 * then every entry is noted here. A new text field or box shows it at once, with the cursor where it was; when the part is ready the
 * page is told, with the events a person's own entry makes. The page must not save before that. A field is known by its
 * id, or by its place in its part.
 */
(function () {
    'use strict';

    const PART = 'data-bw-carry';
    const READY = 'data-bw-carry-ready';
    const FIELDS = 'input:not([type="file"]):not([type="hidden"]), select, textarea';

    // What was entered, by part and field: { part, id, index, field, value, checked }.
    const entries = new Map();
    let path = null;
    let lastFocused = null;

    const observer = new MutationObserver(carryOver);

    const fieldsOf = part => Array.from(part.querySelectorAll(FIELDS));

    function note(event) {
        const field = event.target instanceof Element && event.target.matches(FIELDS) ? event.target : null;
        const part = field && field.closest('[' + PART + ']');
        if (!part || part.hasAttribute(READY)) {
            return;
        }
        if (path !== location.pathname) {
            entries.clear();
            path = location.pathname;
        }
        const name = part.getAttribute(PART);
        const index = fieldsOf(part).indexOf(field);
        entries.set(name + '#' + (field.id || index), { part: name, id: field.id, index, field, value: field.value, checked: field.checked });
        observer.observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: [READY] });
    }

    function carryOver() {
        if (path !== location.pathname) {
            entries.clear();
        }
        entries.forEach((entry, key) => {
            const part = document.querySelector('[' + PART + '="' + entry.part + '"]');
            const field = part && (entry.id ? document.getElementById(entry.id) : fieldsOf(part)[entry.index]);
            if (!field) {
                return;
            }
            if (field !== entry.field) {
                show(entry, field);
            }
            if (part.hasAttribute(READY)) {
                entries.delete(key);
                if (!fill(entry, field)) {
                    return;
                }
                field.dispatchEvent(new Event('input', { bubbles: true }));
                field.dispatchEvent(new Event('change', { bubbles: true }));
            }
        });
        if (entries.size === 0) {
            observer.disconnect();
            // An old password field is not kept only because it was the last one in use.
            if (lastFocused && !lastFocused.isConnected) {
                lastFocused = null;
            }
        }
    }

    // False when the field can't take it (a grade the live list doesn't offer): it then stays as the page has it.
    function fill(entry, field) {
        if (field.type === 'select-one' && !Array.from(field.options).some(o => o.value === entry.value)) {
            return false;
        }
        if (field.type === 'checkbox' || field.type === 'radio') {
            field.checked = entry.checked;
        } else if (field.value !== entry.value) {
            field.value = entry.value;
        }
        return true;
    }

    // The live page's own field, in place of the one that was typed into: with the focus and the cursor of that one.
    function show(entry, field) {
        const old = entry.field;
        entry.field = field;
        // A list waits for the hand-over: if its choices change before that, it would show one the page knows nothing of.
        if (field.type !== 'select-one') {
            fill(entry, field);
        }
        if (lastFocused === old && document.activeElement === document.body) {
            field.focus({ preventScroll: true });
            if (typeof old.selectionStart === 'number') {
                field.setSelectionRange(old.selectionStart, old.selectionEnd);
            }
        }
    }

    document.addEventListener('focusin', event => { lastFocused = event.target; });
    document.addEventListener('input', note);
    document.addEventListener('change', note);
})();
