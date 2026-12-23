/** Per card: its name and the space between its last visible content and its inner edge, with the folding cards opened. */
export const cardEnds = page => page.evaluate(() => {
    document.querySelectorAll('.profile-collapsible').forEach(d => { d.open = true; });
    return [...document.querySelectorAll('.profile-section-card, .profile-collapsible')].map(card => {
        const inside = [...card.querySelectorAll('p, a, button, label, input, select, summary, .confirm-action')].map(e => e.getBoundingClientRect()).filter(r => r.height > 0 && r.width > 0);
        const bottom = Math.max(...inside.map(r => r.bottom));
        return { card: card.querySelector('h2, summary')?.textContent.trim(), space: Math.round(card.getBoundingClientRect().bottom - 1 - bottom) };
    });
});
