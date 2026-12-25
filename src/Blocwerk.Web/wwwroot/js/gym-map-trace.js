/*
 * The picture a floor is traced from: loaded from the server, put there and taken away. How strongly it shows is kept in
 * the page only. It is no part of the draft and of its undo steps.
 */
const AWAY = 'The server could not be reached. Try again.';

export class Trace {
    /* base: the address the floors' pictures are under; publishing has the calls. */
    constructor(ui, publishing, base) {
        Object.assign(this, { ui, publishing, base, floors: new Map(), changed: Date.now(), begins: false });
    }

    floor(id) {
        if (!this.floors.has(id)) {
            this.floors.set(id, { image: null, strength: 60 });
            this.load(id);
        }
        return this.floors.get(id);
    }

    /* A floor without a picture answers 404, and nothing is shown. */
    load(id) {
        const floor = this.floors.get(id);
        const image = new Image();
        image.addEventListener('load', () => {
            floor.image = image;
            this.ui.render();
        });
        image.src = `${this.base}${id}?v=${this.changed++}`;
    }

    /* What lies under a floor's drawing, or null. */
    under(id) {
        const { image, strength } = this.floor(id);
        return image ? { image, strength: strength / 100 } : null;
    }

    /* What was drawn is stored first: the server knows the floor then. */
    async put(sheet, id, file) {
        const { ui } = this;
        this.begins = ui.saver.revision === 0;
        Object.assign(sheet, { loading: true, refused: null });
        ui.render();
        try {
            sheet.refused = await ui.saver.flush()
                ? await this.publishing.call('PutPicture', id, globalThis.DotNet.createJSStreamReference(file))
                : 'The map is not saved yet. Try again.';
            // A map nobody has drawn on began on the server with the picture, naming nobody: go on from that.
            if (!sheet.refused && ui.saver.revision === 0) {
                ui.saver.revision = (await this.publishing.call('Latest')).revision;
            }
        } catch {
            sheet.refused = AWAY;
        }
        this.begins = false;
        sheet.loading = false;
        if (!sheet.refused) {
            this.floor(id);
            this.load(id);
            if (ui.sheet === sheet) {
                ui.sheet = null;
            }
            ui.say('The picture lies under the drawing');
        }
        ui.render();
    }

    async remove(sheet, id) {
        try {
            sheet.refused = await this.publishing.call('RemovePicture', id);
            if (!sheet.refused) {
                this.floor(id).image = null;
            }
        } catch {
            sheet.refused = AWAY;
        }
        this.ui.render();
    }
}
