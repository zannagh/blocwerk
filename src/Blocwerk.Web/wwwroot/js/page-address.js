/*
 * Changes one query value of the page's own address without a navigation: what a reload has to know to come back to the
 * same work (the hangboard's session). The entry is replaced, so Back does not go through every state.
 */
export function setQuery(path, name, value) {
    // The answer of a slow save may come after a link has already led elsewhere: that entry is not ours.
    if (location.pathname !== path) {
        return;
    }

    const url = new URL(location.href);
    if (value) {
        url.searchParams.set(name, value);
    } else {
        url.searchParams.delete(name);
    }

    if (url.href !== location.href) {
        history.replaceState(history.state, '', url.href);
        if (window.bwNav && window.bwNav.replaced) {
            window.bwNav.replaced();
        }
    }
}
