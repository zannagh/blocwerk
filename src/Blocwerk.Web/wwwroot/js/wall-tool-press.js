/*
 * A press on a tool of the wall editor (WallEditorTools.razor), as Blazor's event "toolpress": a click that also says whether
 * the button was shown as on. A second press puts a tool away, but only for somebody who saw it on: the editor picks a tool by
 * itself too, and the server knows that before the screen does.
 */
window.Blazor.registerCustomEventType('toolpress', {
    browserEventName: 'click',
    createEventArgs: function (e) {
        'use strict';
        const button = e.target.closest('[aria-pressed]');
        return { wasOn: !!button && button.getAttribute('aria-pressed') === 'true' };
    }
});
