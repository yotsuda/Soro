import { test } from 'node:test';
import assert from 'node:assert/strict';
import { claudeCodeStep, mayAsk } from '../../src/mcpOffer';

const yes = async (): Promise<boolean> => true;
const no = async (): Promise<boolean> => false;
const v = '0.1.0';

test('keeps a server that is on Claude Code\'s list current, and remembers one registered by hand', async () => {
    assert.equal(await claudeCodeStep({ registered: true, asked: undefined, version: v }, yes, yes), 'keep');
    assert.equal(await claudeCodeStep({ registered: false, asked: undefined, version: v }, yes, yes), 'remember');
});

test('forgets a server taken off Claude Code\'s list from outside, and asks once more', async () => {
    assert.equal(await claudeCodeStep({ registered: true, asked: undefined, version: v }, yes, no), 'forgetAndAsk');
    assert.equal(await claudeCodeStep({ registered: true, asked: '0.0.9', version: v }, yes, no), 'forgetAndAsk');
    // Not asked after "Don't Ask Again", nor again in the version it was put off in: only forgotten.
    assert.equal(await claudeCodeStep({ registered: true, asked: 'never', version: v }, yes, no), 'forget');
    assert.equal(await claudeCodeStep({ registered: true, asked: v, version: v }, yes, no), 'forget');
});

test('concludes nothing when Claude Code is not found', async () => {
    let looked = false;
    const list = async (): Promise<boolean> => { looked = true; return false; };
    assert.equal(await claudeCodeStep({ registered: true, asked: undefined, version: v }, no, list), 'nothing');
    assert.equal(looked, false);
});

test('asks one who never answered, and not one who said never or put it off in this version', async () => {
    assert.equal(await claudeCodeStep({ registered: false, asked: undefined, version: v }, yes, no), 'ask');
    assert.equal(await claudeCodeStep({ registered: false, asked: '0.0.9', version: v }, yes, no), 'ask');
    assert.equal(await claudeCodeStep({ registered: false, asked: 'never', version: v }, yes, no), 'nothing');
    assert.equal(await claudeCodeStep({ registered: false, asked: v, version: v }, yes, no), 'nothing');
    assert.equal(mayAsk('never', v), false);
});
