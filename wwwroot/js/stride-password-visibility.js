(() => {
    "use strict";
    // The script can be loaded once per document, including enhanced navigation.
    if (window.__stridePasswordVisibility) return;
    window.__stridePasswordVisibility = true;

    const fields = new Map();
    const hosts = new Map();
    const svg = (shown) => `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
        <path d="M2 12s3.6-6.5 10-6.5S22 12 22 12s-3.6 6.5-10 6.5S2 12 2 12Z"/>
        <circle cx="12" cy="12" r="3"/>
        ${shown ? '<path d="M3 3l18 18" stroke-width="2.2"/>' : ''}
    </svg>`;

    let pending = false;
    let blazorRegistered = false;

    function describe(state) {
        const shown = state.input.type === "text" && state.revealed;
        if (state.shown === shown) return;
        state.shown = shown;
        const label = shown ? "Hide password" : "Show password";
        state.button.setAttribute("aria-label", label);
        state.button.title = label;
        state.button.innerHTML = svg(shown);
    }

    function mask(state) {
        if (state.revealed && state.input.type === "text") {
            state.input.type = "password";
        }
        state.revealed = false;
        describe(state);
    }

    function maskAll() {
        for (const state of fields.values()) mask(state);
    }

    function place(state) {
        const { input, host, button } = state;
        const rect = input.getBoundingClientRect();
        if (rect.width === 0 || rect.height === 0 || input.hidden || getComputedStyle(input).visibility === "hidden") {
            if (!button.hidden) button.hidden = true;
            return;
        }
        const bounds = host.getBoundingClientRect();
        // Use the existing parent as positioning context; do not move the input.
        const left = rect.right - bounds.left - host.clientLeft + host.scrollLeft - 42;
        const top = rect.top - bounds.top - host.clientTop + host.scrollTop + 2;
        button.style.left = Math.max(0, left) + "px";
        button.style.top = Math.max(0, top) + "px";
        button.style.height = Math.max(0, rect.height - 4) + "px";
        const disabled = input.disabled || input.readOnly;
        if (button.disabled !== disabled) button.disabled = disabled;
        if (button.hidden) button.hidden = false;
    }

    const resizeObserver = typeof ResizeObserver === "undefined" ? null :
        new ResizeObserver(() => schedule());

    function attach(input) {
        const host = input.parentElement;
        if (!host || fields.has(input)) return;

        if (!hosts.has(host)) {
            const addClass = getComputedStyle(host).position === "static";
            if (addClass) host.classList.add("stride-password-host");
            hosts.set(host, { count: 0, addClass });
        }
        hosts.get(host).count++;
        const button = document.createElement("button");
        button.type = "button";
        button.className = "stride-password-eye";
        if (input.id) button.setAttribute("aria-controls", input.id);
        const state = { input, host, button, revealed: false, shown: null };
        fields.set(input, state);
        input.classList.add("stride-password-field");
        // Append after existing label/validation markup, preserving Blazor's DOM.
        host.appendChild(button);
        describe(state);
        button.addEventListener("click", (event) => {
            event.preventDefault();
            if (input.disabled || input.readOnly || !input.isConnected) return;
            if (input.type === "password") {
                input.type = "text";
                state.revealed = true;
                describe(state);
            } else {
                mask(state);
            }
            // Do not read, copy, transmit, store, or modify the password value.
        });
        resizeObserver?.observe(input);
        place(state);
    }

    function detach(state) {
        const { input, host, button } = state;
        mask(state);
        resizeObserver?.unobserve(input);
        button.remove();
        input.classList.remove("stride-password-field");
        fields.delete(input);
        const h = hosts.get(host);
        if (h && --h.count === 0) {
            if (h.addClass) host.classList.remove("stride-password-host");
            hosts.delete(host);
        }
    }

    function refresh() {
        for (const state of fields.values()) {
            const { input, host, button } = state;
            if (!input.isConnected || input.parentElement !== host || button.parentElement !== host ||
                (input.type !== "password" && !(state.revealed && input.type === "text"))) {
                detach(state);
                continue;
            }
            if (input.type === "password") state.revealed = false;
            if (input.disabled || input.readOnly) mask(state);
            describe(state);
            place(state);
        }
        for (const input of document.querySelectorAll('input[type="password"]')) {
            if (!fields.has(input)) attach(input);
        }
        // Blazor enhanced navigation can replace content without a full page load.
        if (!blazorRegistered && window.Blazor?.addEventListener) {
            window.Blazor.addEventListener("enhancedload", () => {
                maskAll();
                schedule();
            });
            blazorRegistered = true;
        }
    }

    function schedule() {
        if (pending) return;
        pending = true;
        requestAnimationFrame(() => {
            pending = false;
            refresh();
        });
    }

    function start() {
        refresh();
        const observer = new MutationObserver(schedule);
        observer.observe(document.body, {
            childList: true,
            subtree: true,
            attributes: true,
            attributeFilter: ["type", "disabled", "readonly", "hidden", "class"]
        });
        // Restore masking before form submission without interrupting submission.
        document.addEventListener("submit", maskAll, true);
        document.addEventListener("visibilitychange", () => {
            if (document.hidden) maskAll();
        });
        window.addEventListener("pagehide", maskAll);
        window.addEventListener("resize", schedule);
        window.addEventListener("load", schedule, { once: true });
    }

    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", start, { once: true });
    else start();
})();
