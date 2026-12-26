/* The kinds of things on a floor of the builder: where each is listed, what it is called, and the server's sentences. */

export const LISTS = { wall: 'walls', section: 'sections', label: 'labels', climbing: 'climbing', mats: 'mats', stairs: 'stairs' };

/* Closed shapes that are drawn like a section and have no name of their own. */
export const AREAS = ['climbing', 'mats'];

export const TITLES = { wall: 'Wall line', climbing: 'Climbing wall', mats: 'Mats', stairs: 'Stairs' };

/* What is said when a floor has 100 of a kind. */
export const FULL = {
    wall: 'A floor can have at most 100 wall lines.',
    climbing: 'A floor can have at most 100 climbing walls.',
    mats: 'A floor can have at most 100 mats.',
    stairs: 'A floor can have at most 100 stairs.',
};
