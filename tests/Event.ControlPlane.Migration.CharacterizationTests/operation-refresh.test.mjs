// ABOUTME: Checks the browser scheduler with deterministic timers and platform-only assertions.
// ABOUTME: Proves single-flight, terminal, disconnect, generation and disposal behavior without claiming browser authentication.

import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";

const source = await readFile(new URL(
    "../../src/Event.ControlPlane.Client/wwwroot/js/operation-refresh.js", import.meta.url), "utf8");
const { create } = await import(`data:text/javascript;base64,${Buffer.from(source).toString("base64")}`);

function timers(t) {
    const pending = new Map();
    let id = 0;
    t.mock.method(globalThis, "setTimeout", (callback, delay) => {
        assert.equal(delay, 2000);
        pending.set(++id, callback);
        return id;
    });
    t.mock.method(globalThis, "clearTimeout", key => pending.delete(key));
    return {
        get count() { return pending.size; },
        run() {
            assert.equal(pending.size, 1);
            const [key, callback] = pending.entries().next().value;
            pending.delete(key);
            return callback();
        }
    };
}

test("one callback stays outstanding while a newer generation waits", async t => {
    const clock = timers(t);
    const calls = [];
    let complete;
    const scheduler = create({ invokeMethodAsync: (method, generation) => {
        calls.push([method, generation]);
        return new Promise(resolve => { complete = resolve; });
    } });
    scheduler.watch(1);
    const refresh = clock.run();
    scheduler.watch(2);
    assert.equal(clock.count, 0);
    assert.equal(calls.length, 1);
    complete(false);
    await refresh;
    assert.equal(clock.count, 1);
    const next = clock.run();
    assert.deepEqual(calls, [
        ["RefreshOperationFromBrowserAsync", 1],
        ["RefreshOperationFromBrowserAsync", 2]
    ]);
    complete(false);
    await next;
    assert.equal(clock.count, 0);
    scheduler.dispose();
});

test("terminal response stops refresh", async t => {
    const clock = timers(t);
    const scheduler = create({ invokeMethodAsync: async () => false });
    scheduler.watch(1);
    await clock.run();
    assert.equal(clock.count, 0);
    scheduler.dispose();
});

test("failed circuit invocation is not replayed", async t => {
    const clock = timers(t);
    let calls = 0;
    const scheduler = create({ invokeMethodAsync: async () => {
        calls++;
        throw new Error("disconnected");
    } });
    scheduler.watch(1);
    await clock.run();
    assert.equal(calls, 1);
    assert.equal(clock.count, 0);
    scheduler.dispose();
});

test("clearing selection cancels the scheduled refresh", t => {
    const clock = timers(t);
    const scheduler = create({ invokeMethodAsync: () => assert.fail("unexpected refresh") });
    scheduler.watch(1);
    scheduler.watch(null);
    assert.equal(clock.count, 0);
    scheduler.dispose();
});

test("disposal during a callback cannot schedule or restart work", async t => {
    const clock = timers(t);
    let complete;
    const scheduler = create({ invokeMethodAsync: () => new Promise(resolve => { complete = resolve; }) });
    scheduler.watch(1);
    const refresh = clock.run();
    scheduler.dispose();
    complete(true);
    await refresh;
    scheduler.watch(2);
    assert.equal(clock.count, 0);
});

test("a successful nonterminal read schedules exactly one next activity", async t => {
    const clock = timers(t);
    const scheduler = create({ invokeMethodAsync: async () => true });
    scheduler.watch(1);
    scheduler.watch(1);
    await clock.run();
    assert.equal(clock.count, 1);
    scheduler.dispose();
    assert.equal(clock.count, 0);
});
