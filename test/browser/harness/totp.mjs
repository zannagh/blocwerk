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
