const { test, expect } = require('@playwright/test');

test('Spotify Like appears in both media widgets and saves only a matching song', async ({ page }) => {
  await page.addInitScript(() => {
    const pages = ['Home', 'Music'].map((title, i) => ({ id: `p${i}`, title, enabled: true,
      widgets: [{ id: `m${i}`, type: 'media', x: 0, y: 0, w: 12, h: 6 }] }));
    const config = JSON.stringify({ pages, night: { enabled: false }, rules: [], shortcuts: [] });
    localStorage.setItem('cfg', config);
    localStorage.setItem('pb-demo-config', config);
  });
  await page.goto('/panel/');
  await page.evaluate(async () => {
    window.savedTracks = [];
    window.spotifyTitle = 'Song';
    const original = window.fetch;
    window.fetch = (url, options) => {
      if (String(url).includes('/controls/spotify/state')) return Promise.resolve(new Response(JSON.stringify({ connected: true, current: { id: 'spotify:track:1234567890123456789012', name: window.spotifyTitle, artist: 'Artist' } }), { headers: { 'content-type': 'application/json' } }));
      if (String(url).includes('/controls/spotify/action/favorite')) {
        window.savedTracks.push(new URL(url, location.href).searchParams.get('id'));
        return Promise.resolve(new Response(JSON.stringify({ ok: true }), { headers: { 'content-type': 'application/json' } }));
      }
      return original(url, options);
    };
    window.onAppPause(true);
    const main = await import('/panel/main.js');
    main.applyState({ ts: Date.now() + 1e12, evSeq: 0, media: { app: 'Spotify', title: 'Song', artist: 'Artist', playing: true, durMs: 200000, posMs: 0, artId: 0, canSeek: true } });
  });
  await expect(page.locator('.m-like')).toHaveCount(2);
  const like = page.locator('[data-id="p0"] .m-like');
  await expect(like).toBeVisible();
  await like.click();
  await expect.poll(() => page.evaluate(() => window.savedTracks.length)).toBe(1);
  expect(await page.evaluate(() => window.savedTracks[0])).toBe('spotify:track:1234567890123456789012');
  await page.evaluate(() => { window.spotifyTitle = 'Different song'; });
  await like.click();
  await expect(page.getByText('Spotify is playing a different song. Refresh and try again.')).toBeVisible();
  expect(await page.evaluate(() => window.savedTracks.length)).toBe(1);
});
