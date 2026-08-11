(() => {
    'use strict';
    if (window.__newDeskDomExtractorInstalled) return;
    window.__newDeskDomExtractorInstalled = true;

    const clip = (value, length = 4096) => String(value || '').replace(/\s+/g, ' ').trim().slice(0, length);
    const blockedAttribute = /^(?:value|srcdoc|style|on[a-z]+)$/i;

    function isBlockedField(element) {
        if (!(element instanceof HTMLInputElement)) return false;
        const type = (element.getAttribute('type') || '').toLowerCase();
        const autocomplete = (element.getAttribute('autocomplete') || '').toLowerCase();
        return type === 'password' || type === 'hidden' || autocomplete === 'current-password' || autocomplete === 'new-password';
    }

    function readValue(element, extractionKind, attributeName) {
        if (!element || isBlockedField(element)) return null;
        if (extractionKind === 'CssAttribute') {
            if (!attributeName || blockedAttribute.test(attributeName)) return null;
            return clip(element.getAttribute(attributeName));
        }
        if (element instanceof HTMLInputElement || element instanceof HTMLTextAreaElement || element instanceof HTMLSelectElement)
            return clip(element.getAttribute('aria-label') || element.getAttribute('placeholder') || '');
        return clip(element.innerText || element.textContent || '');
    }

    function querySelectors(message) {
        const selectors = Array.isArray(message.selectors) ? message.selectors.slice(0, 20) : [];
        for (let index = 0; index < selectors.length; index++) {
            try {
                const matches = document.querySelectorAll(selectors[index]);
                for (const element of matches) {
                    const value = readValue(element, message.extractionKind, message.attributeName);
                    if (value) return { success: true, value, selectorIndex: index, recovered: false };
                }
            } catch {
            }
        }
        return null;
    }

    function recoverDeterministically(message) {
        const fingerprint = message.fingerprint;
        if (!fingerprint || !fingerprint.tagName) return null;
        const tagName = String(fingerprint.tagName).toLowerCase();
        const attributes = fingerprint.stableAttributes && typeof fingerprint.stableAttributes === 'object'
            ? fingerprint.stableAttributes
            : {};
        const nearbyTokens = clip(fingerprint.nearbyText, 512).toLowerCase().split(/[^\p{L}\p{N}_]+/u).filter(token => token.length >= 3).slice(0, 20);
        const candidates = [];
        for (const element of Array.from(document.querySelectorAll(tagName)).slice(0, 2000)) {
            if (isBlockedField(element)) continue;
            let score = 2;
            for (const [name, expected] of Object.entries(attributes).slice(0, 12)) {
                if (/(auth|token|secret|session|csrf|cookie|pass|bearer)/i.test(name)) continue;
                if (element.getAttribute(name) === expected) score += 4;
            }
            if (fingerprint.parentTag && element.parentElement && element.parentElement.tagName.toLowerCase() === String(fingerprint.parentTag).toLowerCase()) score += 2;
            const context = clip(element.parentElement ? (element.parentElement.innerText || element.parentElement.textContent || '') : '', 1024).toLowerCase();
            score += Math.min(4, nearbyTokens.filter(token => context.includes(token)).length);
            const value = readValue(element, message.extractionKind, message.attributeName);
            if (value) candidates.push({ element, value, score });
        }
        candidates.sort((left, right) => right.score - left.score);
        if (!candidates.length || candidates[0].score < 6) return null;
        if (candidates.length > 1 && candidates[0].score === candidates[1].score) return null;
        return { success: true, value: candidates[0].value, selectorIndex: null, recovered: true };
    }

    window.chrome.webview.addEventListener('message', event => {
        const message = event.data;
        if (!message || message.command !== 'extract' || !message.requestId) return;
        const result = querySelectors(message) || recoverDeterministically(message) || {
            success: false,
            value: '',
            selectorIndex: null,
            recovered: false
        };
        window.chrome.webview.postMessage({
            type: 'extractionResult',
            requestId: String(message.requestId).slice(0, 64),
            success: result.success,
            value: clip(result.value),
            selectorIndex: result.selectorIndex,
            recovered: result.recovered
        });
    });
})();
