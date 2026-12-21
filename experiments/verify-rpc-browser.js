// Playwright MCP browser_run_code_unsafe after opening the --rpc-demo URL.
async (page) => {
    const check = (condition, message) => { if (!condition) throw new Error(message); };
    const calculate = page.getByRole('button', { name: 'Выполнить RPC-запрос' });
    const status = page.locator('#status');
    await calculate.click();
    await page.locator('#status.ok').waitFor();
    const reply = JSON.parse(await page.locator('#result').textContent());
    check(reply.result.sum === 19 && reply.result.product === 84, 'Unexpected calculation');
    check(/^\d+\.\d мс$/.test(await page.locator('#time').innerText()), 'Missing RPC duration');

    const [download] = await Promise.all([
        page.waitForEvent('download'),
        page.getByRole('button', { name: 'Сгенерировать и скачать файл' }).click()
    ]);
    check(download.suggestedFilename() === 'demo_test.txt' && !await download.failure(), 'Download failed');
    const stream = await download.createReadStream();
    let content = '';
    for await (const chunk of stream) content += chunk.toString();
    check(content.trim() === 'RpcWebDemo: DEMO_CREATE_FILE', 'Unexpected file content');

    await page.evaluate(() => rpc('UNKNOWN', {}));
    check(await status.innerText() === 'UNKNOWN_COMMAND', 'Command error missing');
    await page.setViewportSize({ width: 360, height: 800 });
    check(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'Horizontal overflow');
    await page.setViewportSize({ width: 1100, height: 750 });
    await calculate.click();
    await page.locator('#status.ok').waitFor();
    return 'Calculation, duration, automatic download, file contents, unknown command and narrow screen verified.';
}
