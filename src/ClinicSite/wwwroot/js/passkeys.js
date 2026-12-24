// Bridge between Blazor and the browser's WebAuthn API (navigator.credentials).
// The API sends the options as JSON with base64url; the browser wants ArrayBuffers. The answer goes the other way.

const toBytes = (b64url) => {
    const b64 = b64url.replace(/-/g, "+").replace(/_/g, "/").padEnd(Math.ceil(b64url.length / 4) * 4, "=");
    return Uint8Array.from(atob(b64), (c) => c.charCodeAt(0)).buffer;
};

const toText = (buffer) => {
    if (!buffer) return null;
    let binary = "";
    for (const byte of new Uint8Array(buffer)) binary += String.fromCharCode(byte);
    return btoa(binary).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
};

// only the error's name (NotAllowedError, InvalidStateError...) goes back to C#: the message varies by browser
const call = async (action) => {
    try {
        return await action();
    } catch (e) {
        throw new Error(e?.name || "Error");
    }
};

const descriptors = (list) => (list ?? []).map((c) => ({ ...c, id: toBytes(c.id) }));

// null fields make some browsers reject the options
const withoutNulls = (json) => JSON.parse(json, (_, v) => (v === null ? undefined : v));

/** True if the browser supports passkeys (WebAuthn). */
export function isSupported() {
    return typeof window.PublicKeyCredential === "function";
}

/** Creates a passkey. Takes the API's options (JSON) and returns the authenticator's answer (JSON). */
export async function create(optionsJson) {
    const o = withoutNulls(optionsJson);
    const publicKey = {
        ...o,
        challenge: toBytes(o.challenge),
        user: { ...o.user, id: toBytes(o.user.id) },
        excludeCredentials: descriptors(o.excludeCredentials),
    };
    const credential = await call(() => navigator.credentials.create({ publicKey }));
    const r = credential.response;
    return JSON.stringify({
        id: credential.id,
        rawId: toText(credential.rawId),
        type: credential.type,
        response: {
            attestationObject: toText(r.attestationObject),
            clientDataJSON: toText(r.clientDataJSON),
            transports: typeof r.getTransports === "function" ? r.getTransports() : [],
        },
        clientExtensionResults: credential.getClientExtensionResults?.() ?? {},
    });
}

/** Uses a passkey (to sign in or confirm the identity). Returns the authenticator's signature (JSON). */
export async function get(optionsJson) {
    const o = withoutNulls(optionsJson);
    const publicKey = {
        ...o,
        challenge: toBytes(o.challenge),
        allowCredentials: descriptors(o.allowCredentials),
    };
    const credential = await call(() => navigator.credentials.get({ publicKey }));
    const r = credential.response;
    return JSON.stringify({
        id: credential.id,
        rawId: toText(credential.rawId),
        type: credential.type,
        response: {
            authenticatorData: toText(r.authenticatorData),
            clientDataJSON: toText(r.clientDataJSON),
            signature: toText(r.signature),
            userHandle: toText(r.userHandle),
        },
        clientExtensionResults: credential.getClientExtensionResults?.() ?? {},
    });
}
