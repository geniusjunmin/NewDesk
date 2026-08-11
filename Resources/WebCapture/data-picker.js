(() => {
    'use strict';
    if (window.__newDeskDataPickerInstalled) return;
    window.__newDeskDataPickerInstalled = true;

    let selectionMode = false;
    let currentTarget = null;
    let overlay = null;
    let tooltip = null;
    const maxTextLength = 4096;

    const clip = (value, length = maxTextLength) => String(value || '').replace(/\s+/g, ' ').trim().slice(0, length);
    const escapeCss = value => window.CSS && CSS.escape
        ? CSS.escape(value)
        : String(value).replace(/[^a-zA-Z0-9_-]/g, character => `\\${character}`);

    function ensureOverlay() {
        if (overlay && tooltip) return;
        overlay = document.createElement('div');
        overlay.setAttribute('data-newdesk-picker-ui', 'highlight');
        overlay.style.cssText = 'position:fixed;display:none;pointer-events:none;z-index:2147483646;border:2px solid #3b82f6;background:rgba(59,130,246,.16);box-sizing:border-box;';
        tooltip = document.createElement('div');
        tooltip.setAttribute('data-newdesk-picker-ui', 'tooltip');
        tooltip.style.cssText = 'position:fixed;display:none;pointer-events:none;z-index:2147483647;max-width:360px;padding:7px 10px;border-radius:6px;background:#111827;color:#fff;font:12px/1.4 system-ui,sans-serif;box-shadow:0 4px 16px rgba(0,0,0,.28);';
        (document.documentElement || document.body).append(overlay, tooltip);
    }

    function hideOverlay() {
        if (overlay) overlay.style.display = 'none';
        if (tooltip) tooltip.style.display = 'none';
        currentTarget = null;
    }

    function isPickerUi(element) {
        return element && element.closest && element.closest('[data-newdesk-picker-ui]');
    }

    function isBlockedField(element) {
        if (!(element instanceof HTMLInputElement)) return false;
        const type = (element.getAttribute('type') || '').toLowerCase();
        const autocomplete = (element.getAttribute('autocomplete') || '').toLowerCase();
        return type === 'password' || autocomplete === 'current-password' || autocomplete === 'new-password';
    }

    function elementText(element) {
        if (element instanceof HTMLInputElement || element instanceof HTMLTextAreaElement || element instanceof HTMLSelectElement) {
            return clip(element.getAttribute('aria-label') || element.getAttribute('placeholder') || '');
        }
        return clip(element.innerText || element.textContent || '');
    }

    function showOverlay(element) {
        ensureOverlay();
        const rect = element.getBoundingClientRect();
        if (!rect || rect.width <= 0 || rect.height <= 0) {
            hideOverlay();
            return;
        }
        currentTarget = element;
        overlay.style.left = `${Math.max(0, rect.left)}px`;
        overlay.style.top = `${Math.max(0, rect.top)}px`;
        overlay.style.width = `${rect.width}px`;
        overlay.style.height = `${rect.height}px`;
        overlay.style.display = 'block';

        const text = isBlockedField(element) ? '安全原因，密码字段不能作为动态数据源。' : `点击选择：${elementText(element) || element.tagName.toLowerCase()}`;
        tooltip.textContent = text;
        tooltip.style.left = `${Math.max(8, Math.min(window.innerWidth - 370, rect.left))}px`;
        tooltip.style.top = `${Math.max(8, rect.top - 38)}px`;
        tooltip.style.display = 'block';
    }

    function stableAttributes(element) {
        const result = {};
        const allowed = new Set(['id', 'class', 'role', 'aria-label', 'aria-labelledby', 'title', 'itemprop', 'name', 'type', 'autocomplete']);
        const sensitiveName = /(auth|token|secret|session|csrf|cookie|pass|bearer)/i;
        for (const attribute of Array.from(element.attributes || []).slice(0, 48)) {
            const name = attribute.name.toLowerCase();
            if (!(allowed.has(name) || name.startsWith('data-')) || sensitiveName.test(name)) continue;
            const value = clip(attribute.value, 512);
            if (value) result[name] = value;
            if (Object.keys(result).length >= 32) break;
        }
        return result;
    }

    function isLikelyRandomToken(token) {
        const value = String(token || '');
        if (!value || value.length > 72) return true;
        if (/^[0-9a-f]{8}-[0-9a-f]{4}-[1-5][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i.test(value)) return true;
        if (/^[0-9a-f]{10,}$/i.test(value)) return true;
        if (/^(?:css|jsx)-[a-z0-9_-]*\d[a-z0-9_-]*$|^_[a-z0-9]{6,}$/i.test(value)) return true;
        if (/^:r[0-9a-z]+:$|^react(?:-|_)?select.*\d/i.test(value)) return true;
        return value.length >= 14 && /[a-z]/i.test(value) && /\d/.test(value) && /^[a-z0-9_-]+$/i.test(value);
    }

    function stableSimpleSelector(element) {
        if (!element || element.nodeType !== Node.ELEMENT_NODE) return '';
        if (element.id && !isLikelyRandomToken(element.id)) return `#${escapeCss(element.id)}`;
        for (const name of ['data-testid', 'data-test', 'data-id', 'data-qa', 'itemprop', 'name', 'aria-label']) {
            const value = element.getAttribute(name);
            if (value && value.length <= 128 && !/(auth|token|secret|session|csrf|cookie|pass|bearer)/i.test(name))
                return `${element.tagName.toLowerCase()}[${name}="${String(value).replace(/"/g, '\\"')}"]`;
        }
        const classes = Array.from(element.classList || []).filter(name => name.length <= 64 && !isLikelyRandomToken(name)).slice(0, 2);
        return classes.length ? `${element.tagName.toLowerCase()}.${classes.map(escapeCss).join('.')}` : element.tagName.toLowerCase();
    }

    function verifySelector(selector, element, strategy) {
        try {
            const matches = Array.from(document.querySelectorAll(selector));
            if (!matches.includes(element)) return null;
            const selectedText = elementText(element);
            const selectedValueMatchCount = matches.filter(match => elementText(match) === selectedText).length;
            return { selector, matchCount: matches.length, selectedValueMatchCount, strategy };
        } catch {
            return null;
        }
    }

    function selectorCandidates(element) {
        const details = [];
        const add = (selector, strategy) => {
            if (!selector || selector.length > 2048 || details.some(candidate => candidate.selector === selector) || details.length >= 5) return;
            const verified = verifySelector(selector, element, strategy);
            if (verified) details.push(verified);
        };
        if (element.id && !isLikelyRandomToken(element.id)) add(`#${escapeCss(element.id)}`, 'stable-id');

        for (const name of ['data-testid', 'data-test', 'data-id', 'data-qa', 'itemprop', 'name', 'aria-label']) {
            const value = element.getAttribute(name);
            if (value && value.length <= 128) add(`${element.tagName.toLowerCase()}[${name}="${String(value).replace(/"/g, '\\"')}"]`, 'stable-attribute');
        }

        const classes = Array.from(element.classList || []).filter(name => name.length <= 64 && !isLikelyRandomToken(name)).slice(0, 3);
        if (classes.length) add(`${element.tagName.toLowerCase()}.${classes.map(escapeCss).join('.')}`, 'stable-class');

        const parentSelector = stableSimpleSelector(element.parentElement);
        const childSelector = stableSimpleSelector(element);
        if (parentSelector && childSelector) add(`${parentSelector} > ${childSelector}`, 'parent-child');

        const path = [];
        let node = element;
        while (node && node.nodeType === Node.ELEMENT_NODE && path.length < 5) {
            let part = node.tagName.toLowerCase();
            const parent = node.parentElement;
            if (parent) {
                const siblings = Array.from(parent.children).filter(child => child.tagName === node.tagName);
                if (siblings.length > 1) part += `:nth-of-type(${siblings.indexOf(node) + 1})`;
            }
            path.unshift(part);
            node = parent;
        }
        add(path.join(' > '), 'nth-of-type');
        add(element.tagName.toLowerCase(), 'element');
        return details;
    }

    function xpathFor(element) {
        const parts = [];
        let node = element;
        while (node && node.nodeType === Node.ELEMENT_NODE && parts.length < 12) {
            const tag = node.tagName.toLowerCase();
            let index = 1;
            let sibling = node.previousElementSibling;
            while (sibling) {
                if (sibling.tagName === node.tagName) index++;
                sibling = sibling.previousElementSibling;
            }
            parts.unshift(`${tag}[${index}]`);
            node = node.parentElement;
        }
        return `/${parts.join('/')}`.slice(0, 2048);
    }

    function sendSelection(element) {
        const rect = element.getBoundingClientRect();
        const text = elementText(element);
        const parent = element.parentElement;
        const selectors = selectorCandidates(element);
        const payload = {
            type: 'elementSelected',
            pageUrl: location.href.slice(0, 4096),
            pageTitle: clip(document.title, 512),
            tagName: element.tagName.toLowerCase(),
            text,
            innerText: text,
            attributes: stableAttributes(element),
            selectorCandidates: selectors.map(candidate => candidate.selector),
            selectorDetails: selectors,
            xpathFallback: xpathFor(element),
            rect: { x: rect.x, y: rect.y, width: rect.width, height: rect.height },
            nearbyText: clip(parent ? (parent.innerText || parent.textContent || '') : '', maxTextLength),
            parentTag: parent ? parent.tagName.toLowerCase() : ''
        };
        window.chrome.webview.postMessage(payload);
    }

    document.addEventListener('mousemove', event => {
        if (!selectionMode) return;
        const target = event.composedPath ? event.composedPath().find(item => item instanceof Element) : event.target;
        if (!(target instanceof Element) || isPickerUi(target)) return;
        if (target !== currentTarget) showOverlay(target);
    }, true);

    document.addEventListener('click', event => {
        if (!selectionMode) return;
        const target = event.composedPath ? event.composedPath().find(item => item instanceof Element) : event.target;
        if (!(target instanceof Element) || isPickerUi(target)) return;
        event.preventDefault();
        event.stopPropagation();
        event.stopImmediatePropagation();
        if (isBlockedField(target)) {
            showOverlay(target);
            return;
        }
        selectionMode = false;
        hideOverlay();
        sendSelection(target);
    }, true);

    window.chrome.webview.addEventListener('message', event => {
        const message = event.data;
        if (!message || message.command !== 'startSelection') return;
        selectionMode = true;
        ensureOverlay();
    });

    window.addEventListener('pagehide', hideOverlay);
})();
