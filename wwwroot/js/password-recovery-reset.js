(() => {
    const id = document.getElementById("Id");
    const token = document.getElementById("Token");
    const submit = document.getElementById("submit-reset");
    const missing = document.getElementById("missing-link");
    if (!id || !token || !submit || !missing) return;

    // Keep the credential out of the URL query, referrer and normal server access logs.
    if (location.hash) {
        const fields = new URLSearchParams(location.hash.slice(1));
        id.value = fields.get("id") || "";
        token.value = fields.get("token") || "";
        history.replaceState(null, "", location.pathname);
    }
    const valid = /^[0-9a-f]{32}$/i.test(id.value) &&
        /^[A-Za-z0-9_-]{43}$/.test(token.value);
    submit.disabled = !valid;
    missing.hidden = valid;
})();
