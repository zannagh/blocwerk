import crypto from 'node:crypto';

/** The six digits an authenticator app shows for the Base32 `secret`, `steps` half minutes from now. */
export function totpCode(secret, steps = 0) {
    const bits = [...secret.replace(/[\s=]/g, '').toUpperCase()]
        .map(c => 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'.indexOf(c).toString(2).padStart(5, '0')).join('');
    const key = Buffer.from(bits.match(/.{8}/g).map(b => parseInt(b, 2)));
    const counter = Buffer.alloc(8);
    counter.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30000) + steps));
    const hash = crypto.createHmac('sha1', key).update(counter).digest();
    const number = hash.readUInt32BE(hash[19] & 15) & 0x7fffffff;
    return String(number % 1000000).padStart(6, '0');
}

const HALF_MINUTE = 30000;
const lastStep = new Map();

/**
 * A code of `secret` that was not given out before: the server takes each one once, and those of the half minute before
 * and after now. Waits when it has given out all three.
 */
export async function unusedCode(secret) {
    // Five seconds to type it in, or the oldest one would run out on the way.
    const oldest = Math.floor((Date.now() + 5000) / HALF_MINUTE) - 1;
    const step = Math.max(oldest, (lastStep.get(secret) ?? 0) + 1);
    lastStep.set(secret, step);
    const wait = ((step - 1) * HALF_MINUTE) + 500 - Date.now();
    if (wait > 0) {
        await new Promise(resolve => setTimeout(resolve, wait));
    }
    return totpCode(secret, step - Math.floor(Date.now() / HALF_MINUTE));
}
