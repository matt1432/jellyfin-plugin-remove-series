const itemSurfaces = new Map();
let lastContext = null;

const germanText = {
    continueWatchingSeries: 'Serie aus Weiterschauen entfernen',
    continueWatchingEpisode: 'Folge aus Weiterschauen entfernen',
    nextUp: 'Serie aus Als Nächstes entfernen',
    seriesTitle: 'Serie entfernen?',
    episodeTitle: 'Folge entfernen?',
    seriesMessage: (name, list) => `Die bisherigen Folgen ${name ? `von „${name}“` : 'dieser Serie'} werden aus „${list}“ entfernt. Später gestartete Folgen können wieder erscheinen. Dein Wiedergabestand bleibt unverändert.`,
    episodeMessage: name => `${name ? `„${name}“` : 'Diese Folge'} wird aus „Weiterschauen“ entfernt. Dein Wiedergabestand bleibt unverändert.`,
    cancel: 'Abbrechen',
    remove: 'Entfernen',
    seriesRemoved: 'Serie wurde entfernt.',
    episodeRemoved: 'Folge wurde entfernt.',
    undo: 'Rückgängig',
    failed: 'Der Eintrag konnte nicht entfernt werden.',
    continueLabel: 'Weiterschauen',
    nextLabel: 'Als Nächstes'
};

// jellyfin-web titles Continue Watching differently in fr and fr-CA.
const frenchText = continueLabel => ({
    continueWatchingSeries: `Retirer la série de « ${continueLabel} »`,
    continueWatchingEpisode: `Retirer l'épisode de « ${continueLabel} »`,
    nextUp: 'Retirer la série de « À suivre »',
    seriesTitle: 'Retirer la série ?',
    episodeTitle: "Retirer l'épisode ?",
    seriesMessage: (name, list) => `Les épisodes existants ${name ? `de « ${name} »` : 'de cette série'} seront retirés de « ${list} ». Les épisodes lus plus tard pourront réapparaître. Votre progression de lecture ne changera pas.`,
    episodeMessage: name => `${name ? `« ${name} »` : 'Cet épisode'} sera retiré de « ${continueLabel} ». Votre progression de lecture ne changera pas.`,
    cancel: 'Annuler',
    remove: 'Retirer',
    seriesRemoved: 'Série retirée.',
    episodeRemoved: 'Épisode retiré.',
    undo: 'Annuler',
    failed: "L'élément n'a pas pu être retiré.",
    continueLabel,
    nextLabel: 'À suivre'
});

const englishText = {
    continueWatchingSeries: 'Remove series from Continue Watching',
    continueWatchingEpisode: 'Remove episode from Continue Watching',
    nextUp: 'Remove series from Next Up',
    seriesTitle: 'Remove series?',
    episodeTitle: 'Remove episode?',
    seriesMessage: (name, list) => `Existing episodes ${name ? `of “${name}”` : 'of this series'} will be removed from “${list}”. Episodes played later can appear again. Your playback progress will not change.`,
    episodeMessage: name => `${name ? `“${name}”` : 'This episode'} will be removed from “Continue Watching”. Your playback progress will not change.`,
    cancel: 'Cancel',
    remove: 'Remove',
    seriesRemoved: 'Series removed.',
    episodeRemoved: 'Episode removed.',
    undo: 'Undo',
    failed: 'The item could not be removed.',
    continueLabel: 'Continue Watching',
    nextLabel: 'Next Up'
};

// jellyfin-web sets <html lang> from the user's display language, which is also the
// language of the row titles that detectSurface reads.
export function currentText() {
    const language = (globalThis.document?.documentElement?.lang || globalThis.navigator?.language || '').toLowerCase();
    if (language.startsWith('de')) return germanText;
    if (language === 'fr-ca') return frenchText('Reprendre le visionnement');
    if (language.startsWith('fr')) return frenchText('Continuer à regarder');
    return englishText;
}

export function normalizeId(value) {
    const match = String(value || '').match(/[0-9a-f]{32}|[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/i);
    return match ? match[0].replaceAll('-', '').toLowerCase() : null;
}

export function classifyRequest(value) {
    let pathname;
    try {
        pathname = new URL(typeof value === 'string' ? value : value?.url || '', document.baseURI).pathname.toLowerCase();
    } catch {
        return null;
    }
    if (/\/(?:users\/[^/]+\/)?items\/resume$/.test(pathname) || /\/useritems\/resume$/.test(pathname)) {
        return 'continue-watching';
    }
    if (/\/shows\/nextup$/.test(pathname) || /\/nextup$/.test(pathname)) {
        return 'next-up';
    }
    return null;
}

export function getItemId(element) {
    if (!element) return null;
    const card = element.closest?.('.card, [data-id], [data-itemid]') || element;
    const direct = normalizeId(card.dataset?.id || card.dataset?.itemid || card.getAttribute?.('data-id'));
    if (direct) return direct;
    const link = card.querySelector?.('a[href*="id="], a[href*="/Items/"]');
    return normalizeId(link?.href);
}

export function actionModesForSurface(surface) {
    if (surface === 'continue-watching') return ['episode', 'series'];
    if (surface === 'next-up') return ['series'];
    return [];
}

function rememberItems(payload, surface) {
    const items = payload?.Items || payload?.items || [];
    for (const item of items) {
        const itemId = normalizeId(item.Id || item.id);
        const seriesId = normalizeId(item.SeriesId || item.seriesId);
        if (!itemId || !seriesId) continue;
        const current = itemSurfaces.get(itemId) || new Map();
        current.set(surface, {
            seriesId,
            seriesName: item.SeriesName || item.seriesName || item.Name || item.name || 'Series',
            episodeName: item.Name || item.name || 'Episode'
        });
        itemSurfaces.set(itemId, current);
    }
}

function patchFetch() {
    if (window.__removeSeriesFetchPatched) return;
    window.__removeSeriesFetchPatched = true;
    const originalFetch = window.fetch.bind(window);
    window.fetch = async function patchedFetch(input, init) {
        const response = await originalFetch(input, init);
        const surface = classifyRequest(input);
        if (surface && response.ok) {
            response.clone().json().then(payload => rememberItems(payload, surface)).catch(() => {});
        }
        return response;
    };
}

function patchXhr() {
    if (window.__removeSeriesXhrPatched) return;
    window.__removeSeriesXhrPatched = true;
    const originalOpen = XMLHttpRequest.prototype.open;
    const originalSend = XMLHttpRequest.prototype.send;
    const surfaces = new WeakMap();
    XMLHttpRequest.prototype.open = function patchedOpen(method, url, ...rest) {
        surfaces.set(this, classifyRequest(url));
        return originalOpen.call(this, method, url, ...rest);
    };
    XMLHttpRequest.prototype.send = function patchedSend(...args) {
        const surface = surfaces.get(this);
        if (surface) {
            this.addEventListener('load', () => {
                if (this.status < 200 || this.status >= 300) return;
                try {
                    const payload = typeof this.response === 'string'
                        ? JSON.parse(this.response)
                        : this.response;
                    rememberItems(payload, surface);
                } catch { /* Ignore non-JSON responses. */ }
            }, { once: true });
        }
        return originalSend.apply(this, args);
    };
}

function detectSurface(card, itemId) {
    const section = card?.closest?.('.homeSection, section, .verticalSection');
    const heading = section?.querySelector?.('.sectionTitle, h2, h3')?.textContent?.trim().toLowerCase() || '';
    if (/weiterschauen|continue watching|continuer à regarder|reprendre le visionnement/.test(heading)) return 'continue-watching';
    if (/als nächstes|next up|à suivre/.test(heading)) return 'next-up';
    const known = itemSurfaces.get(itemId);
    return known?.size === 1 ? known.keys().next().value : null;
}

export function captureContext(event) {
    const card = event.target?.closest?.('.card');
    if (!card) return;
    if (event.type === 'click' && !event.target.closest('.btnCardOptions, [data-action="menu"], [aria-label*="More"], [aria-label*="Mehr"]')) return;
    if (event.type === 'pointerdown' && event.pointerType !== 'touch') return;
    lastContext = null;
    const itemId = getItemId(card);
    const surface = itemId && detectSurface(card, itemId);
    if (itemId && surface && card.dataset?.type === 'Episode') {
        const item = itemSurfaces.get(itemId)?.get(surface);
        const seriesLink = card.querySelector?.('.textActionButton[data-type="Series"]');
        lastContext = {
            itemId,
            surface,
            card,
            seriesId: item?.seriesId || normalizeId(seriesLink?.dataset?.id),
            seriesName: item?.seriesName || seriesLink?.textContent?.trim() || null,
            episodeName: item?.episodeName || null,
            capturedAt: Date.now()
        };
    }
}

// Mirrors jellyfin-web's actionSheet item markup and copies the classes of an item
// already in the sheet, which vary with layout (mobile, TV, shaded), so web and
// theme styles for menu items apply to these too.
function createActionButton(context, mode, itemClassName) {
    const text = currentText();
    const button = document.createElement('button');
    button.type = 'button';
    button.setAttribute('is', 'emby-button');
    button.className = `${itemClassName} removeSeriesAction removeSeriesAction-${mode}`;
    const label = mode === 'episode'
        ? text.continueWatchingEpisode
        : context.surface === 'continue-watching' ? text.continueWatchingSeries : text.nextUp;
    button.innerHTML = `<span class="actionsheetMenuItemIcon listItemIcon listItemIcon-transparent material-icons playlist_remove" aria-hidden="true"></span><div class="listItemBody actionsheetListItemBody"><div class="listItemBodyText actionSheetItemText">${label}</div></div>`;
    button.addEventListener('click', () => removeTarget(context, mode));
    return button;
}

function injectAction(sheet) {
    if (sheet.querySelector('.removeSeriesAction') || !lastContext || Date.now() - lastContext.capturedAt > 30000) return;
    const container = sheet.querySelector('.actionSheetScroller, .scrollSlider') || sheet;
    const itemClassName = sheet.querySelector('.actionSheetMenuItem')?.className
        || 'listItem listItem-button actionSheetMenuItem emby-button';
    actionModesForSurface(lastContext.surface).forEach(mode => container.appendChild(createActionButton(lastContext, mode, itemClassName)));
}

export function scanActionSheets(root = document) {
    if (root.matches?.('.actionSheet, .actionSheetContent')) {
        injectAction(root.closest('.actionSheet') || root);
    }
    root.querySelectorAll?.('.actionSheet:not(.hide), .actionSheetContent').forEach(node => injectAction(node.closest('.actionSheet') || node));
}

function apiUrl(path) {
    const client = window.ApiClient || window.apiClient;
    if (client?.getUrl) return client.getUrl(path.replace(/^\//, ''));
    return new URL(`../${path.replace(/^\//, '')}`, document.baseURI).href;
}

export function authHeaders() {
    const client = window.ApiClient || window.apiClient;
    const token = typeof client?.accessToken === 'function' ? client.accessToken() : client?.accessToken;
    return {
        'Content-Type': 'application/json',
        ...(token ? { Authorization: `MediaBrowser Token="${token}"` } : {})
    };
}

async function removeTarget(context, mode) {
    const text = currentText();
    const listName = context.surface === 'continue-watching' ? text.continueLabel : text.nextLabel;
    const title = mode === 'episode' ? text.episodeTitle : text.seriesTitle;
    const message = mode === 'episode'
        ? text.episodeMessage(context.episodeName)
        : text.seriesMessage(context.seriesName, listName);
    if (!await confirmDialog(title, message)) return;
    try {
        const response = await fetch(apiUrl('/RemoveSeries/Exclusions'), {
            method: 'POST',
            headers: authHeaders(),
            credentials: 'same-origin',
            body: JSON.stringify({ itemId: context.itemId, surface: context.surface, mode })
        });
        if (!response.ok) throw new Error(`HTTP ${response.status}`);
        const result = await response.json();
        const targetId = normalizeId(result.targetId || result.TargetId)
            || (mode === 'episode' ? context.itemId : context.seriesId);
        context.seriesId = normalizeId(result.seriesId || result.SeriesId) || context.seriesId;
        const hiddenCards = hideCards(context, mode);
        document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true }));
        showToast(mode === 'episode' ? text.episodeRemoved : text.seriesRemoved, text.undo,
            () => undoRemoval(targetId, context.surface, mode, hiddenCards));
    } catch (error) {
        console.error('[RemoveSeries]', error);
        showToast(text.failed);
    }
}

function hideCards(context, mode) {
    const hidden = [];
    document.querySelectorAll('.card').forEach(card => {
        const itemId = getItemId(card);
        const info = itemSurfaces.get(itemId)?.get(context.surface);
        const seriesId = info?.seriesId
            || normalizeId(card.querySelector?.('.textActionButton[data-type="Series"]')?.dataset?.id);
        const matches = mode === 'episode'
            ? itemId === context.itemId
            : card === context.card || (context.seriesId && seriesId === context.seriesId);
        if (matches && detectSurface(card, itemId) === context.surface) {
            hidden.push({ card, display: card.style.display });
            card.style.display = 'none';
        }
    });
    return hidden;
}

async function undoRemoval(targetId, surface, mode, hiddenCards) {
    const text = currentText();
    try {
        const response = await fetch(apiUrl(`/RemoveSeries/Exclusions/${surface}/${mode}/${targetId}`), {
            method: 'DELETE',
            headers: authHeaders(),
            credentials: 'same-origin'
        });
        if (!response.ok) throw new Error(`HTTP ${response.status}`);
        hiddenCards.forEach(({ card, display }) => { if (card.isConnected) card.style.display = display; });
    } catch (error) {
        console.error('[RemoveSeries]', error);
        showToast(text.failed);
    }
}

function confirmDialog(title, message) {
    const text = currentText();
    return new Promise(resolve => {
        const overlay = document.createElement('div');
        overlay.className = 'removeSeriesOverlay';
        overlay.innerHTML = `<div class="removeSeriesDialog" role="dialog" aria-modal="true" aria-labelledby="removeSeriesTitle"><h2 id="removeSeriesTitle"></h2><p></p><div><button class="removeSeriesCancel">${text.cancel}</button><button class="removeSeriesConfirm">${text.remove}</button></div></div>`;
        overlay.querySelector('h2').textContent = title;
        overlay.querySelector('p').textContent = message;
        const finish = result => { overlay.remove(); resolve(result); };
        overlay.querySelector('.removeSeriesCancel').addEventListener('click', () => finish(false));
        overlay.querySelector('.removeSeriesConfirm').addEventListener('click', () => finish(true));
        overlay.addEventListener('click', event => { if (event.target === overlay) finish(false); });
        document.body.appendChild(overlay);
        overlay.querySelector('.removeSeriesConfirm').focus();
    });
}

function showToast(message, actionLabel, action) {
    document.querySelector('.removeSeriesToast')?.remove();
    const toast = document.createElement('div');
    toast.className = 'removeSeriesToast';
    toast.textContent = message;
    if (actionLabel && action) {
        const button = document.createElement('button');
        button.textContent = actionLabel;
        button.addEventListener('click', () => { toast.remove(); action(); });
        toast.appendChild(button);
    }
    document.body.appendChild(toast);
    setTimeout(() => toast.remove(), 8000);
}

function addStyles() {
    const style = document.createElement('style');
    style.textContent = `.removeSeriesOverlay{position:fixed;inset:0;z-index:100000;background:#000a;display:grid;place-items:center;padding:1rem}.removeSeriesDialog{width:min(28rem,100%);background:#202020;color:#fff;border-radius:.5rem;padding:1.25rem;box-shadow:0 1rem 3rem #0008}.removeSeriesDialog h2{margin:0 0 .75rem}.removeSeriesDialog p{line-height:1.45}.removeSeriesDialog>div{display:flex;justify-content:flex-end;gap:.5rem;margin-top:1rem}.removeSeriesDialog button,.removeSeriesToast button{border:0;border-radius:.25rem;padding:.65rem 1rem;font-weight:600;cursor:pointer}.removeSeriesConfirm{background:#00a4dc;color:#fff}.removeSeriesCancel{background:#444;color:#fff}.removeSeriesToast{position:fixed;z-index:100001;left:50%;bottom:2rem;transform:translateX(-50%);display:flex;align-items:center;gap:1rem;background:#111;color:#fff;border-radius:.35rem;padding:.8rem 1rem;box-shadow:0 .5rem 2rem #0008}.removeSeriesToast button{background:transparent;color:#00a4dc;padding:.25rem}`;
    document.head.appendChild(style);
}

if (typeof window !== 'undefined' && typeof document !== 'undefined') {
    (window.__removeSeriesEarly || []).forEach(([payload, surface]) => rememberItems(payload, surface));
    window.__removeSeriesCaptureHandler = rememberItems;
    patchFetch();
    patchXhr();
    addStyles();
    document.addEventListener('contextmenu', captureContext, true);
    document.addEventListener('click', captureContext, true);
    document.addEventListener('pointerdown', captureContext, true);
    const start = () => {
        scanActionSheets();
        new MutationObserver(mutations => mutations.forEach(mutation => mutation.addedNodes.forEach(node => {
            if (node.nodeType === Node.ELEMENT_NODE) scanActionSheets(node);
        }))).observe(document.body, { childList: true, subtree: true });
    };
    if (document.body) start(); else document.addEventListener('DOMContentLoaded', start, { once: true });
    console.info('[RemoveSeries] web integration loaded');
}
