const { test, expect } = require('@playwright/test');

test('Spotify Like toggles in both widgets and rejects a mismatched song', async ({ page }) => {
  await page.addInitScript(() => {
    const pages = ['Home', 'Music'].map((title, i) => ({ id: i ? 'music' : 'home', title, enabled: true,
      widgets: [{ id: `m${i}`, type: 'media', x: 0, y: 0, w: 12, h: 6 }] }));
    const config = JSON.stringify({ pages, night: { enabled: false }, rules: [], shortcuts: [] });
    localStorage.setItem('cfg', config);
    localStorage.setItem('pb-demo-config', config);
  });
  await page.goto('/panel/');
  await page.evaluate(async () => {
    window.savedTracks = [];
    window.playlistAdds = [];
    window.spotifyTitle = 'Song';
    window.isLiked = false;
    const original = window.fetch;
    window.fetch = (url, options) => {
      const state = () => ({ ok: true, liked: window.isLiked, current: { id: 'spotify:track:1234567890123456789012', name: window.spotifyTitle, artist: 'Artist, Guest' } });
      if (String(url).includes('/controls/spotify/liked')) return Promise.resolve(new Response(JSON.stringify(state()), { headers: { 'content-type': 'application/json' } }));
      if (String(url).includes('/controls/spotify/playlists')) return Promise.resolve(new Response(JSON.stringify({ ...state(), playlists: [{ id: 'abcdefghijklmnopqrstuv', name: 'My playlist' }, { id: 'abcdefghijklmnopqrstu2', name: 'Z playlist' }] }), { headers: { 'content-type': 'application/json' } }));
      if (String(url).includes('/controls/spotify/action/add-to-playlist')) {
        window.playlistAdds.push(new URL(url, location.href).searchParams.get('track'));
        return Promise.resolve(new Response(JSON.stringify({ ok: true }), { headers: { 'content-type': 'application/json' } }));
      }
      if (String(url).includes('/controls/spotify/action/toggle-favorite')) {
        window.savedTracks.push(new URL(url, location.href).searchParams.get('id'));
        window.isLiked = !window.isLiked;
        return Promise.resolve(new Response(JSON.stringify(state()), { headers: { 'content-type': 'application/json' } }));
      }
      return original(url, options);
    };
    window.onAppPause(true);
    const main = await import('/panel/main.js');
    main.applyState({ ts: Date.now() + 1e12, evSeq: 0, media: { app: 'Spotify', title: 'Song', artist: 'Artist', playing: true, durMs: 200000, posMs: 0, artId: 0, canSeek: true } });
  });
  await expect(page.locator('.m-like')).toHaveCount(2);
  const like = page.locator('[data-id="home"] .m-like');
  await expect(like).toBeVisible();
  await like.click();
  await expect.poll(() => page.evaluate(() => window.savedTracks.length)).toBe(1);
  expect(await page.evaluate(() => window.savedTracks[0])).toBe('spotify:track:1234567890123456789012');
  await expect(like).toHaveAttribute('aria-pressed', 'true');
  await like.click();
  await expect.poll(() => page.evaluate(() => window.savedTracks.length)).toBe(2);
  await expect(like).toHaveAttribute('aria-pressed', 'false');
  await page.evaluate(() => { window.spotifyTitle = 'Different song'; });
  await like.click();
  await expect(page.getByText('Spotify is playing a different song. Refresh and try again.')).toBeVisible();
  expect(await page.evaluate(() => window.savedTracks.length)).toBe(2);
  await page.evaluate(() => { window.spotifyTitle = 'Song'; });
  await page.getByRole('button', { name: /2 · Music/ }).click();
  await expect(page.locator('[data-id="home"] .m-playlist')).toBeHidden();
  await page.locator('[data-id="music"] .m-playlist').click();
  const picker = page.getByRole('dialog', { name: 'Add to playlist' });
  await picker.getByRole('button', { name: 'M', exact: true }).click();
  await expect(picker.getByRole('button', { name: 'Z playlist' })).toBeHidden();
  await page.getByRole('dialog', { name: 'Add to playlist' }).getByRole('button', { name: 'My playlist' }).click();
  await expect.poll(() => page.evaluate(() => window.playlistAdds.length)).toBe(1);
  expect(await page.evaluate(() => window.playlistAdds[0])).toBe('spotify:track:1234567890123456789012');
});
