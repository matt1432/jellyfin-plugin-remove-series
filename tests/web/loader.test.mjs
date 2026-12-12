import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import vm from 'node:vm';

const loader = await readFile(new URL('../../src/Jellyfin.Plugin.RemoveSeries/Web/loader.js', import.meta.url), 'utf8');

function browser() {
    const appended = [];
    const originalFetch = async () => ({ ok: false });
    class FakeXMLHttpRequest {
        open() {}
        send() {}
    }
    const originalOpen = FakeXMLHttpRequest.prototype.open;
    const window = { fetch: originalFetch };
    const context = {
        window,
        document: {
            baseURI: 'https://example.test/jellyfin/web/',
            createElement: () => ({}),
            head: { appendChild: element => appended.push(element) }
        },
        XMLHttpRequest: FakeXMLHttpRequest,
        URL,
        WeakMap
    };
    return { context, window, appended, originalFetch, originalOpen, FakeXMLHttpRequest };
}

test('loader patches requests and loads the web module only once when injected twice', () => {
    const page = browser();
    vm.runInNewContext(loader, page.context);
    const patchedFetch = page.window.fetch;
    const patchedOpen = page.FakeXMLHttpRequest.prototype.open;

    vm.runInNewContext(loader, page.context);

    assert.notEqual(patchedFetch, page.originalFetch);
    assert.notEqual(patchedOpen, page.originalOpen);
    assert.equal(page.window.fetch, patchedFetch);
    assert.equal(page.FakeXMLHttpRequest.prototype.open, patchedOpen);
    assert.equal(page.appended.length, 1);
    assert.equal(page.appended[0].type, 'module');
    assert.match(page.appended[0].src, /^https:\/\/example\.test\/jellyfin\/RemoveSeries\/Web\/plugin\.js/);
});
