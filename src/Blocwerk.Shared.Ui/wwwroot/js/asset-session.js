/*
 * bwAssetSession — what a page load decides about the wall-asset cache before anything else runs (design 2026-10-21
 * §6.6), and the ledger the rest of the page writes through.
 *
 * begin(): reads the page's `bw-partition` meta and acting user (`data-bw-user`), applies the wipe decision
 * (asset-wipe.js decide), records the new label and user tag in the ledger's meta, and fires the identity change when
 * it applies. Under a real label it also deletes every bw-a1-* cache and ledger row of any other partition, every
 * start, so nothing a stale tab or worker wrote under an older identity survives.
 *
 * IDENTITY MIRROR. The label and user tag are also kept in localStorage (asset-mirror.js). A degraded ledger (a pending
 * upgrade, refused storage) starts empty, so it reads the previous identity from there: a sign-out or another user
 * is still announced (bw:identity-changed, the deploy drafts cleared). When localStorage cannot be read either, the
 * previous user counts as unknown and changed, so it fails towards announcing (the drafts go), never towards keeping.
 *
 * THE 401 LOCK (PR 3.5, asset-lock.js): before the wipes, the lock is resolved: an `anon` page saying `expired` after
 * a `u-` label locks it, the same label unlocks it, and anything else drops it. A kept lock's label joins every wipe's
 * keep set here, the every-start sweep's included, so a normal start never wipes it early and another identity always
 * does. The mirror carries the lock too, so a degraded page keeps it as well.
 *
 * THE KIOSK MARK (PR 3.15). The mirror's `kiosk` says whether the last Server page was a kiosk tablet's (its body's
 * data-bw-kiosk, set for every identity on it, or a `k-` label). The offline client reads it to tell a tablet that may
 * keep nothing (`none`: every answer `no-store`) from a device with nothing saved: the tablet shows "Not available
 * offline". It is a display hint only: it grants no read, and a `none` label holds nothing to read.
 *
 * WHAT A PAGE WITHOUT STORAGE DID. It deletes the caches but cannot reach the durable rows, nor the lock in the ledger's
 * meta. Every partition it had to delete (a Clear, a sign-out, another person, a dropped lock) stays in the mirror's
 * `cleared`, through every degraded start, and the next durable start drops those partitions before anything reads them
 * (the client's start does it too). An unlock by the same person is noted as `unlocked`: only then does the next durable
 * start take the stored lock as unlocked and keep its data; a lock that is gone for any other reason is deleted.
 * arriving() notes what the start will delete before the ledger is even opened, from the mirror alone, and begin() again
 * from what the ledger says: a page closed while its storage hangs has then still said it.
 *
 * guard(): a ledger whose writes (putAsset, updateWall, putMine) go through only while the ledger's `activePartition` is the
 * row's partition. A tab still showing an old identity (another tab signed out or in since) can then never rewrite
 * rows for the partition it no longer owns. putMine also needs a `u-` row: a kiosk or share page never stores marks.
 */
window.bwAssetSession = (function () {
    'use strict';

    const PROTO = 1;
    const REAL_LABEL = /^(anon|[uk]-[a-z2-7]{20})$/;
    const USER_LABEL = /^u-[a-z2-7]{20}$/;
    const OWNED_LABEL = /^[uk]-[a-z2-7]{20}$/;
    const ME_CURSOR_KEY = 'bw-me-cursor';
    // Equal to no user tag, so an unreadable mirror counts as a changed user.
    const UNKNOWN_TAG = '\u0000unknown';
    // How long a disagreement between ledger and mirror must stand (checkOwner): a start writes one right after the other.
    const SETTLE_MS = 200;
    const SETTLE_LOOKS = 5;
    let wrote = null;

    const Mirror = () => window.bwAssetMirror;

    /** The identity mirror; with `patch`, merged into it (asset-lock.js keeps its `locked` current). */
    const mirror = (win, patch) => (patch ? Mirror().patch(win, patch) : Mirror().read(win));

    // What the last start recorded: the ledger's meta, or on a degraded ledger the mirror. A durable ledger that holds no
    // lock takes the mirror's for the same label (a degraded page locked it), so its 7 days run from the first lock.
    function previousOf(win, ledger, stored) {
        const saved = mirror(win);
        const cleared = Mirror().clearedOf(saved);
        if (!ledger.degraded) {
            // A degraded page dropped or unlocked the stored lock, which its memory ledger could not record: the mirror wins.
            const fate = stored.locked ? Mirror().fateOf(saved, stored.locked.label) : null;
            if (fate === 'dropped') {
                return Object.assign({}, stored, { locked: null, dropLocked: stored.locked.label, cleared });
            }
            if (fate === 'unlocked') {
                // As if that page had written it here: this start then decides about an active label, as after any sign-in.
                return Object.assign({}, stored, { activePartition: saved.unlocked, userTag: saved.userTag, locked: null, unlocked: saved.unlocked, cleared });
            }
            const locked = stored.locked || (saved && saved.locked && saved.locked.label === stored.activePartition ? saved.locked : null);
            return Object.assign({}, stored, { locked, cleared });
        }
        if (!saved) {
            return { activePartition: stored.activePartition, userTag: UNKNOWN_TAG, locked: null, cleared };
        }
        return { activePartition: saved.activePartition ?? null, userTag: saved.userTag, locked: saved.locked || null, unlocked: saved.unlocked, cleared };
    }

    /**
     * What this page's start does, given the device's last state: the wipe decision, the lock, and `going`, the labels it
     * must delete (what a kept lock holds is not among them).
     */
    function planOf(win, meta) {
        const Wipe = win.bwAssetWipe;
        const Lock = win.bwAssetLock;
        const label = pageLabel(win.document);
        // offline.html knows no user: it decides nothing here either.
        const offline = label === 'offline';
        const userTag = offline ? meta.userTag : Wipe.userTagOf(win.document);
        const userChanged = !offline && typeof meta.userTag === 'string' && meta.userTag !== userTag;
        const before = meta.activePartition ?? null;
        const decision = Wipe.decide(before, label, !!Wipe.tokenOf(win.location), userChanged);
        const lockPlan = Lock.plan(before, meta.locked, { label, reason: Lock.signOutOf(win.document), userChanged }, Date.now());
        const kept = [decision.active, lockPlan.lock && lockPlan.lock.label];
        const left = decision.wipe && OWNED_LABEL.test(String(before)) && !kept.includes(before) ? [before] : [];
        const going = [lockPlan.drop, meta.dropLocked].filter(Boolean).concat(left);
        return { label, offline, userTag, userChanged, decision, lockPlan, going };
    }

    /** Before the ledger is opened: notes what this page's start will delete, as far as the mirror knows the device. */
    function arriving(win) {
        const saved = mirror(win);
        if (saved) {
            Mirror().owe(win, planOf(win, saved).going);
        }
    }

    /**
     * What a start leaves in the mirror about deletes and unlocks the disk does not know. Asked at the END of the start:
     * the storage can fail in the middle of it, and another page can have come to owe a delete.
     */
    function unrecorded(win, ledger, meta, { decision, lockPlan, userChanged }) {
        const owed = Mirror().clearedOf(mirror(win));
        const active = decision.active;
        const unlocked = ledger.degraded && USER_LABEL.test(String(active)) && !owed.includes(active)
            && (lockPlan.unlocked || (meta.unlocked === active && !userChanged));
        return { cleared: Mirror().pack(owed), unlocked: unlocked ? active : null };
    }

    // The page is a kiosk tablet's: offline.html (which knows nobody) keeps the last page's mark.
    function kioskOf(win, label, offline) {
        if (offline) {
            const saved = mirror(win);
            return !!(saved && saved.kiosk === true);
        }
        const body = win.document.body;
        return !!(body && body.dataset && body.dataset.bwKiosk) || String(label).startsWith('k-');
    }

    function pageLabel(doc) {
        const meta = doc.querySelector('meta[name="bw-partition"]');
        return meta ? meta.getAttribute('content') : null;
    }

    // The wipes of a start: the labels that must go first (dropPartition settles what they owed), then the decision's, or the every-start sweep of a real label. A kept
    // lock's label joins the keep set of both (asset-lock.js).
    async function applyWipes(Wipe, env, decision, lockPlan, drops) {
        for (const label of new Set(drops)) {
            await Wipe.dropPartition(env, label);
        }
        const keep = decision.keep.concat(lockPlan.lock ? [lockPlan.lock.label] : []);
        if (decision.wipe) {
            await Wipe.wipe(env, keep);
        } else if (REAL_LABEL.test(decision.page)) {
            // Every other partition's caches and rows, every start: a worker that stored under an old label meanwhile
            // (a stale tab, the window before a switch was seen) leaves nothing behind.
            await Wipe.wipe(env, [decision.page].concat(keep));
        }
    }

    /**
     * Returns the label this page caches under: a real label, or 'none' / 'offline' / 'unknown' (caches nothing).
     * `again`: the page's second start, on storage that works again (asset-retry.js). The first one has announced a changed
     * identity already and noted it in the mirror, so only a change since then is announced: the drafts written meanwhile stay.
     */
    async function begin(win, ledger, again) {
        const Wipe = win.bwAssetWipe;
        const Lock = win.bwAssetLock;
        const env = { caches: win.caches, ledger, origin: win.location.origin };
        const stored = await ledger.getMeta();
        const meta = previousOf(win, ledger, stored);
        const { label, offline, userTag, userChanged, decision, lockPlan, going } = planOf(win, meta);
        const told = (again && mirror(win)) || meta;
        const toldUserChanged = !offline && typeof told.userTag === 'string' && told.userTag !== userTag;
        Mirror().owe(win, going);
        await applyWipes(Wipe, env, decision, lockPlan, going.concat(meta.cleared));
        const locked = lockPlan.lock;
        if (decision.active !== stored.activePartition || userTag !== stored.userTag || JSON.stringify(locked) !== JSON.stringify(Lock.valid(stored.locked))) {
            await ledger.setMeta({ activePartition: decision.active, userTag, proto: PROTO, locked });
        }
        // When a `u-` label last became the active one (a sign-in, or the same user back after a lock): a tab that
        // started before it holds answers about the older session, which must not lock or wipe the new one
        // (asset-lock.js refused()).
        if (USER_LABEL.test(String(decision.active)) && decision.active !== stored.activePartition) {
            await ledger.setMeta({ activatedAt: Date.now() });
        }
        const identity = Object.assign({ activePartition: decision.active, userTag, locked, kiosk: kioskOf(win, label, offline) },
            unrecorded(win, ledger, meta, { decision, lockPlan, userChanged }));
        wrote = Mirror().write(win, identity) ? identity : {};
        await Lock.sync(locked, JSON.stringify(locked) !== JSON.stringify(Lock.valid(meta.locked)) || !!lockPlan.drop || !!meta.dropLocked || !!meta.unlocked);
        // Unlocking is the same user coming back (the label is an HMAC of the id): only a changed acting user announces.
        if (lockPlan.unlocked ? toldUserChanged : Wipe.decide(told.activePartition, label, !!Wipe.tokenOf(win.location), toldUserChanged).identityChanged) {
            Wipe.announceIdentityChange(win);
        }
        return decision.page;
    }

    // Where the ledger's label and the mirror's disagree: { active, owner, kept } (`kept`: the lock only the mirror knows), else null.
    async function disagreement(win, ledger) {
        const saved = mirror(win);
        const active = (await ledger.getMeta()).activePartition ?? null;
        if (!saved || !('activePartition' in saved) || saved.activePartition === active || !REAL_LABEL.test(String(active))) {
            return null;
        }
        const lock = win.bwAssetLock.valid(saved.locked);
        return { active, owner: saved.activePartition, kept: lock && lock.label === active ? lock : null };
    }

    /**
     * The offline view checks whose copy it is: the ledger and the identity mirror must name the same label, else nothing
     * is shown and the ledger's partition goes. A label the mirror holds locked is locked here too, and kept. A page that
     * starts in another tab writes the two one after the other, so only what still stands after a moment counts.
     */
    async function checkOwner(win, env) {
        const ledger = env.ledger;
        let found = ledger.degraded ? null : await disagreement(win, ledger);
        for (let looks = 0; found && looks < SETTLE_LOOKS; looks++) {
            await new Promise(resolve => win.setTimeout(resolve, SETTLE_MS));
            const now = await disagreement(win, ledger);
            const stands = JSON.stringify(now) === JSON.stringify(found);
            found = now;
            if (stands) {
                break;
            }
        }
        if (!found) {
            return;
        }
        await ledger.setMeta(found.kept ? { activePartition: found.owner, locked: found.kept } : { activePartition: null });
        if (!found.kept) {
            await win.bwAssetWipe.dropPartition(env, found.active);
        }
    }

    function guard(ledger) {
        const owned = async row => (await ledger.getMeta()).activePartition === row.partition;
        return Object.assign(Object.create(ledger), {
            updateWall: async (partition, wallId, change) => ((await owned({ partition })) ? ledger.updateWall(partition, wallId, change) : undefined),
            putAsset: async row => ((await owned(row)) ? ledger.putAsset(row) : undefined),
            // The viewer's own marks: only a `u-` partition ever holds them (asset-mine.js), and only while it is active.
            putMine: async row => (USER_LABEL.test(String(row && row.partition)) && (await owned(row)) ? ledger.putMine(row) : undefined)
        });
    }

    /**
     * The offline client's own-rows cursor (client-sync.js, one `{ partition, cursor }` entry) names a `u-` label, so it
     * goes whenever that label's data goes or locks (asset-wipe.js wipe and dropPartition, asset-lock.js). Kept only
     * while `keeps(label)` says so.
     */
    function forgetMeCursor(win, keeps) {
        try {
            const stored = JSON.parse(win.localStorage.getItem(ME_CURSOR_KEY) || 'null');
            if (stored && !keeps(stored.partition)) {
                win.localStorage.removeItem(ME_CURSOR_KEY);
            }
        } catch (e) {
            /* no storage: nothing was stored */
        }
    }

    /** What this page's own start wrote into the mirror, whatever another tab has written since; {} when it could not. */
    const own = () => wrote;

    return { arriving, begin, own, checkOwner, guard, pageLabel, mirror, forgetMeCursor };
})();
