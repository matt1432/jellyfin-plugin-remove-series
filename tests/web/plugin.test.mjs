import test from 'node:test';
import assert from 'node:assert/strict';

globalThis.document = { baseURI: 'https://example.test/jellyfin/web/' };

const { normalizeId, classifyRequest, getItemId, actionModesForSurface, authHeaders, captureContext, scanActionSheets, currentText } = await import('../../src/Jellyfin.Plugin.RemoveSeries/Web/plugin.mjs');

test('normalizeId accepts dashed and compact Jellyfin ids', () => {
    assert.equal(normalizeId('44cb2f44-5d12-46eb-9234-93e78ea35d2e'), '44cb2f445d1246eb923493e78ea35d2e');
    assert.equal(normalizeId('/Items/44cb2f445d1246eb923493e78ea35d2e/Images/Primary'), '44cb2f445d1246eb923493e78ea35d2e');
    assert.equal(normalizeId('not-an-id'), null);
});

test('classifyRequest detects current, legacy and base-path home endpoints', () => {
    assert.equal(classifyRequest('/jellyfin/Items/Resume'), 'continue-watching');
    assert.equal(classifyRequest('/jellyfin/Users/abc/Items/Resume'), 'continue-watching');
    assert.equal(classifyRequest('/jellyfin/UserItems/Resume'), 'continue-watching');
    assert.equal(classifyRequest('/jellyfin/Shows/NextUp'), 'next-up');
    assert.equal(classifyRequest('/jellyfin/Items/Latest'), null);
});

test('getItemId uses card data attributes', () => {
    const element = {
        closest: () => ({
            dataset: { id: '44cb2f44-5d12-46eb-9234-93e78ea35d2e' },
            getAttribute: () => null,
            querySelector: () => null
        })
    };
    assert.equal(getItemId(element), '44cb2f445d1246eb923493e78ea35d2e');
});

test('Continue Watching offers episode and series actions while Next Up stays series-only', () => {
    assert.deepEqual(actionModesForSurface('continue-watching'), ['episode', 'series']);
    assert.deepEqual(actionModesForSurface('next-up'), ['series']);
    assert.deepEqual(actionModesForSurface(null), []);
});

test('Jellyfin 12 authorization uses the MediaBrowser scheme', () => {
    globalThis.window = { ApiClient: { accessToken: () => 'test-token' } };
    assert.deepEqual(authHeaders(), {
        'Content-Type': 'application/json',
        Authorization: 'MediaBrowser Token="test-token"'
    });
    delete globalThis.window;
});

test('right-click adds removal actions even without captured API responses', () => {
    const itemId = '44cb2f445d1246eb923493e78ea35d2e';
    const section = { querySelector: () => ({ textContent: 'Weiterschauen' }) };
    const card = {
        dataset: { id: itemId, type: 'Episode' },
        closest: selector => selector.includes('verticalSection') ? section : card
    };
    captureContext({ type: 'contextmenu', target: { closest: () => card } });

    const buttons = [];
    const container = { appendChild: button => buttons.push(button) };
    const sheet = {
        matches: () => true,
        closest: () => sheet,
        querySelector: selector => selector.includes('actionSheetScroller') ? container : null,
        querySelectorAll: () => []
    };
    document.createElement = () => ({ setAttribute() {}, addEventListener() {} });
    scanActionSheets(sheet);
    delete document.createElement;

    assert.equal(buttons.length, 2);
    assert.match(buttons[0].className, /removeSeriesAction-episode/);
    assert.match(buttons[1].className, /removeSeriesAction-series/);

    const nextUpSection = { querySelector: () => ({ textContent: 'Als Nächstes' }) };
    card.closest = selector => selector.includes('verticalSection') ? nextUpSection : card;
    captureContext({ type: 'contextmenu', target: { closest: () => card } });
    buttons.length = 0;
    document.createElement = () => ({ setAttribute() {}, addEventListener() {} });
    scanActionSheets(sheet);
    delete document.createElement;
    assert.equal(buttons.length, 1);
    assert.match(buttons[0].className, /removeSeriesAction-series/);
});

function withLanguages(htmlLang, browserLang, run) {
    const navigator = Object.getOwnPropertyDescriptor(globalThis, 'navigator');
    Object.defineProperty(globalThis, 'navigator', { value: { language: browserLang }, configurable: true });
    document.documentElement = { lang: htmlLang };
    try {
        run();
    } finally {
        delete document.documentElement;
        Object.defineProperty(globalThis, 'navigator', navigator);
    }
}

test('text follows the Jellyfin display language before the browser language', () => {
    withLanguages('fr', 'en-US', () => assert.equal(currentText().nextUp, 'Retirer la série de « À suivre »'));
    withLanguages('fr-CA', 'de-DE', () => assert.equal(currentText().continueWatchingSeries, 'Retirer la série de « Reprendre le visionnement »'));
    withLanguages('fr', 'en-US', () => assert.equal(currentText().continueWatchingSeries, 'Retirer la série de « Continuer à regarder »'));
    withLanguages('de', 'fr-FR', () => assert.equal(currentText().nextUp, 'Serie aus Als Nächstes entfernen'));
    withLanguages('', 'fr-FR', () => assert.equal(currentText().undo, 'Annuler'));
    withLanguages('es', 'fr-FR', () => assert.equal(currentText().nextUp, 'Remove series from Next Up'));
});

test('French home row titles offer the matching removal actions', () => {
    const itemId = '44cb2f445d1246eb923493e78ea35d2e';
    const buttons = [];
    const container = { appendChild: button => buttons.push(button) };
    const sheet = {
        matches: () => true,
        closest: () => sheet,
        querySelector: selector => selector.includes('actionSheetScroller') ? container : null,
        querySelectorAll: () => []
    };
    const actionsFor = heading => {
        const section = { querySelector: () => ({ textContent: heading }) };
        const card = {
            dataset: { id: itemId, type: 'Episode' },
            querySelector: () => null,
            closest: selector => selector.includes('verticalSection') ? section : card
        };
        captureContext({ type: 'contextmenu', target: { closest: () => card } });
        buttons.length = 0;
        document.createElement = () => ({ setAttribute() {}, addEventListener() {} });
        scanActionSheets(sheet);
        delete document.createElement;
        return buttons.map(button => button.className.match(/removeSeriesAction-(\w+)/)[1]);
    };

    assert.deepEqual(actionsFor('À suivre'), ['series']);
    assert.deepEqual(actionsFor('Continuer à regarder'), ['episode', 'series']);
    assert.deepEqual(actionsFor('Reprendre le visionnement'), ['episode', 'series']);
});

test('injected actions reuse the markup of the menu items around them', () => {
    const itemId = '44cb2f445d1246eb923493e78ea35d2e';
    const nativeItem = { className: 'listItem listItem-button actionSheetMenuItem actionsheet-xlargeFont emby-button' };
    const buttons = [];
    const container = { appendChild: button => buttons.push(button) };
    const sheet = {
        matches: () => true,
        closest: () => sheet,
        querySelector: selector => {
            if (selector.includes('actionSheetScroller')) return container;
            if (selector === '.actionSheetMenuItem') return nativeItem;
            return null;
        },
        querySelectorAll: () => []
    };
    const section = { querySelector: () => ({ textContent: 'Next Up' }) };
    const card = {
        dataset: { id: itemId, type: 'Episode' },
        querySelector: () => null,
        closest: selector => selector.includes('verticalSection') ? section : card
    };
    captureContext({ type: 'contextmenu', target: { closest: () => card } });
    document.createElement = () => ({ setAttribute() {}, addEventListener() {} });
    scanActionSheets(sheet);
    delete document.createElement;

    const button = buttons[0];
    assert.equal(button.className, `${nativeItem.className} removeSeriesAction removeSeriesAction-series`);
    assert.match(button.innerHTML, /<span class="actionsheetMenuItemIcon listItemIcon listItemIcon-transparent material-icons playlist_remove" aria-hidden="true"><\/span>/);
    assert.match(button.innerHTML, /<div class="listItemBody actionsheetListItemBody"><div class="listItemBodyText actionSheetItemText">/);
});
