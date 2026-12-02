// 隔离版本：自动鉴定默认值、草稿取消、保存确认、重置不提前落盘。
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const { chromium } = require('playwright');
const expect = require('playwright/test').expect.configure({ timeout: 20000 });
const root = process.argv[2], data = process.env.MIR2_DATA_ROOT, server = process.env.MIR2_SERVER;
if (!root.includes('/mir2-heroes.presentation.services.') || !path.resolve(data).startsWith(path.resolve(root) + path.sep)) throw new Error('仅允许隔离版本');
(async () => {
    const admin = `http://127.0.0.1:${process.env.MIR2_ADMIN_PORT}`;
    await expect.poll(async () => { try { return (await (await fetch(admin + '/health')).json()).ready; } catch { return false; } }, { timeout: 60000 }).toBe(true);
    const key = fs.readFileSync(path.join(data, 'runtime/admin.key'), 'utf8').trim();
    const headers = { Authorization: `Bearer ${key}`, 'X-Mir2-Version': crypto.createHash('sha256').update(data).digest('hex').toUpperCase() };
    const read = async () => { const r = await fetch(server + '/management/settings', { headers }); assert.equal(r.status, 200); return r.json(); };
    assert.equal((await read()).values.autoIdentifyEquipmentDrops, false);
    const browser = await chromium.launch({ headless: true, ...(process.env.MIR2_BROWSER_EXECUTABLE ? { executablePath: process.env.MIR2_BROWSER_EXECUTABLE } : {}) });
    const page = await browser.newPage({ viewport: { width: 1440, height: 1000 } }); const errors = []; page.on('pageerror', e => errors.push(e.message));
    try {
        await page.goto(admin + '/login');
        const token = await page.locator('input[name="__RequestVerificationToken"]').inputValue();
        assert((await page.request.post(admin + '/auth/login', { form: { key, __RequestVerificationToken: token } })).ok());
        await page.goto(admin + '/settings');
        const edit = () => page.getByRole('dialog').filter({ has: page.getByRole('heading', { name: '编辑系统设置', exact: true }) });
        const prompt = () => page.getByRole('dialog').filter({ has: page.locator('.admin-confirm-message') });
        async function open() { await page.getByRole('button', { name: '编辑', exact: true }).click(); await edit().getByRole('tab', { name: '成长与掉落', exact: true }).click(); }
        const toggle = () => edit().getByRole('checkbox', { name: '掉落装备自动鉴定', exact: true });
        await open(); await expect(toggle()).not.toBeChecked(); await toggle().check();
        await edit().getByRole('button', { name: '取消', exact: true }).click(); await prompt().getByRole('button', { name: '放弃修改', exact: true }).click();
        assert.equal((await read()).values.autoIdentifyEquipmentDrops, false);
        await open(); await toggle().check(); await page.screenshot({ path: path.join(root, 'auto-identify-editor.png') });
        await edit().getByRole('button', { name: '保存', exact: true }).click(); await prompt().getByRole('button', { name: '取消', exact: true }).click();
        assert.equal((await read()).values.autoIdentifyEquipmentDrops, false);
        await edit().getByRole('button', { name: '保存', exact: true }).click(); await prompt().getByRole('button', { name: '保存', exact: true }).click();
        await expect(edit()).toHaveCount(0); assert.equal((await read()).values.autoIdentifyEquipmentDrops, true);
        await page.getByRole('tab', { name: '成长与掉落', exact: true }).click();
        const row = page.locator('.settings-summary:visible tbody tr').filter({ has: page.getByRole('cell', { name: '掉落装备自动鉴定', exact: true }) });
        await expect(row.locator('td').nth(1)).toHaveText('开启'); await expect(row.locator('td').nth(2)).toHaveText('关闭');
        await page.screenshot({ path: path.join(root, 'auto-identify-summary.png') });
        await open(); await edit().getByRole('button', { name: '重置', exact: true }).click(); await prompt().getByRole('button', { name: '重置', exact: true }).click();
        await expect(toggle()).not.toBeChecked(); assert.equal((await read()).values.autoIdentifyEquipmentDrops, true);
        await edit().getByRole('button', { name: '取消', exact: true }).click(); await prompt().getByRole('button', { name: '放弃修改', exact: true }).click();
        assert.deepEqual(errors, []);
        console.log('PASS automatic drop appraisal browser: default off, draft/cancel, save confirmation, current/default values, reset stays draft and no page errors.');
    } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
