const storageKey = key => "gpms.class-backup.v1." + key;
export function history(key) {
    try {
        const v = JSON.parse(localStorage.getItem(storageKey(key)) || "[]");
        return Array.isArray(v) ? v.filter(x => typeof x.fingerprint === "string" && typeof x.createdUtc === "string").slice(0, 10) : [];
    } catch { return []; }
}
export async function downloadBackup(filename, streamReference, key, fingerprint, createdUtc) {
    const buffer = await streamReference.arrayBuffer();
    const url = URL.createObjectURL(new Blob([buffer], { type: "application/zip" }));
    const anchor = document.createElement("a");
    anchor.href = url;
    anchor.download = filename;
    document.body.appendChild(anchor);
    try { anchor.click(); }
    finally { anchor.remove(); setTimeout(() => URL.revokeObjectURL(url), 1500); }
    // Browser dispatch only, not proof that the user retained a file.
    try {
        localStorage.setItem(storageKey(key), JSON.stringify(
            [{fingerprint, createdUtc}, ...history(key)].slice(0,10)));
        return true;
    } catch { return false; }
}
