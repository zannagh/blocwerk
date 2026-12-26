/* The part of a draft for what lies beside the sections: stairs, how thick a wall line is, and the floor as it is drawn. */
import { many } from './gym-map-naming.js';
import { Removing } from './gym-map-removing.js';
import { FULL } from './gym-map-kinds.js';
import { newStairs } from './gym-map-stairs.js';

export class Layers extends Removing {
    /* Puts stairs with their middle at `at`; then they are chosen, so that their handles show. */
    addStairs(at) {
        if (this.floor.stairs.length >= 100) {
            return { refused: FULL.stairs };
        }
        const stairs = { id: crypto.randomUUID(), ...newStairs(this.floor, at) };
        const answer = this.commit('Stairs put there', () => this.floor.stairs.push(stairs));
        if (answer.said) {
            this.pick('stairs', stairs.id);
        }
        return answer;
    }

    /* value: 'thin', 'thick', or null for a normal one. */
    setThickness(value) {
        const chosen = this.chosen;
        const wall = chosen?.kind === 'wall' && this.floor.walls.find(w => w.id === chosen.id);
        if (!wall || (wall.thickness ?? null) === value) {
            return {};
        }
        return this.commit('Thickness changed', () => {
            if (value) {
                wall.thickness = value;
            } else {
                delete wall.thickness;
            }
        });
    }

    /* The floor shown as drawFloor takes it. */
    drawn() {
        const floor = this.floor;
        return {
            ...floor,
            walls: floor.walls.map(w => ({ points: w.points, thickness: w.thickness })),
            sections: floor.sections.filter(s => s.points).map(s => ({
                id: s.id, name: this.nameOf(s), points: s.points, age: 'month', lines: [[many(this.boulders(s.id), 'boulder')]],
            })),
        };
    }
}
