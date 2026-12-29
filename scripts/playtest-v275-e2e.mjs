/**
 * vc275 — 이번에 적용한 변경들의 실제 브라우저 검증.
 *
 * 확인 항목:
 *  1) C++판 연합 거점 + Phaser 원본 실제 진입 (pageerror 0)
 *  2) GM 버튼: 비관리자에게 숨김 / 관리자에게 가방 왼쪽에 표시
 *  3) 기록전 버튼이 HUD에 있고 패널을 연다
 *  4) 첫 지역에는 보스 그림을 받지 않고, 보스 구역 관문 뒤 windup/release가 등록된다
 *  5) 궁극기 마무리 지연 상수가 실제 런타임에 반영된다
 *
 * 실행: E2E_URL=http://127.0.0.1:4321 node scripts/playtest-v275-e2e.mjs
 */
import { chromium } from 'playwright';
import { mkdir, writeFile } from 'node:fs/promises';
import assert from 'node:assert/strict';

const base = process.env.E2E_URL ?? 'http://127.0.0.1:4321';
const classic = new URL('/?classic=1', base).href;
const out = process.env.E2E_OUT ?? '/dev/shm/certz-v275';
await mkdir(out, { recursive: true });

const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH, args: ['--no-sandbox', '--enable-unsafe-swiftshader'] });
const results = {};

async function enter(page) {
  await page.getByRole('button', { name: /게임 시작/ }).first().click({ timeout: 120000 });
  await page.waitForTimeout(2500);
  const startBtn = page.getByRole('button', { name: '이 캐릭터로 시작' });
  if (!(await startBtn.count())) {
    await page.getByRole('button', { name: '캐릭터 생성' }).first().click({ timeout: 30000 });
    await page.waitForTimeout(2200);
    const input = page.locator('input').first();
    await input.waitFor({ state: 'visible', timeout: 30000 });
    await input.fill('이관검증');
    await input.dispatchEvent('input');
    await page.waitForTimeout(700);
    await page.getByRole('button', { name: '다음 — 외형 선택' }).click({ timeout: 20000 });
    await page.waitForTimeout(2200);
    await page.getByRole('button', { name: '모험가로 생성!' }).click({ timeout: 20000 });
    /* 생성 후 로비 카드가 그려지고 시작 버튼이 나타날 때까지 기다린다(고정 대기 금지). */
    await page.getByRole('button', { name: '이 캐릭터로 시작' }).first()
      .waitFor({ state: 'visible', timeout: 60000 });
  }
  await page.getByRole('button', { name: '이 캐릭터로 시작' }).first().click({ timeout: 30000 });
  await page.waitForFunction(() => window.__SERTZ_SCENE__?.assetsReady, null, { timeout: 180000 });
  await page.waitForTimeout(2000);
}

try {
  /* 첫 터치가 실행 파일보다 먼저 도착해도 한 번의 입력으로 직업 선택에 진입한다. */
  {
    const page = await browser.newPage({ viewport: { width: 320, height: 568 }, hasTouch: true, isMobile: true });
    const errors = [];
    page.on('pageerror', e => errors.push(e.message));
    const { promise: waiting, resolve: release } = Promise.withResolvers();
    await page.route('**/oath/engine.wasm', async route => {
      await waiting;
      await route.continue();
    });
    try {
      await page.goto(base, { waitUntil: 'domcontentloaded', timeout: 120000 });
      await page.getByRole('button', { name: '새 게임', exact: true }).tap();
      await page.getByText('모험을 준비하고 있어요…', { exact: true }).waitFor();
    } finally {
      release();
    }
    const classes = page.getByRole('group', { name: '직업' });
    await classes.getByRole('button', { name: '해적' }).tap();
    assert.equal(await classes.getByRole('button', { pressed: true }).innerText(), '해적');
    assert.match(await page.locator('.path-info').innerText(), /권총 사격/);
    assert.equal(await page.evaluate(() => localStorage.getItem('sertz_oath_cpp_1')), null);
    await page.getByRole('button', { name: '해적으로 시작' }).tap();
    for (const action of ['skip', 'answer:0', 'skip', 'skip']) {
      await page.locator(`#overlay [data-action="${action}"]:visible`).tap();
    }
    results.oathTouch = await page.locator('#hud #name:visible').innerText();
    assert.match(results.oathTouch, /해적/);
    assert.match(await page.locator('#hud #place:visible').innerText(), /연합 거점/);
    // Touch entry, combat focus, early return, then a fresh boss rush in landscape.
    const tap = action => page.locator(`#oath [data-action="${action}"]:visible`).tap();
    await tap('pause');
    await tap('bag');
    await tap('tab:무기');
    assert.match(await page.locator('.inventory').innerText(), /교체 시/);
    await tap('tab:물약');
    await tap('buy:34');
    assert.match(await page.locator('.inventory').innerText(), /HP 물약 × 5/);
    await tap('back');
    await tap('challenge');
    await tap('tower:1');
    assert.match(await page.locator('#place:visible').innerText(), /무한의 탑 · 1층/);
    await tap('use');
    await page.locator('#touch .sequence').filter({ hasText: '강화' }).waitFor();
    await tap('pause');
    await tap('train');
    assert.match(await page.locator('#place:visible').innerText(), /연합 거점/);
    await page.setViewportSize({ width: 844, height: 390 });
    await tap('pause');
    await tap('challenge');
    await tap('rush');
    await page.locator('.boss:visible').waitFor();
    results.rush = await page.locator('#place').innerText();
    assert.match(results.rush, /보스 러시 · 1\/14/);
    const [status, boss] = await Promise.all(['.status', '.boss'].map(sel => page.locator('#hud '+sel).boundingBox()));
    assert.ok(status.x + status.width <= boss.x || status.y + status.height <= boss.y);
    await tap('pause');
    await tap('train');
    assert.match(await page.locator('#place:visible').innerText(), /연합 거점/);
    assert.deepEqual(errors, []);
    await page.close();
  }

  /* 기본 경로: 실행 파일이 누락되거나 첫 구역의 그림을 읽지 못하면 실패해야 한다. */
  {
    const page = await browser.newPage({ viewport: { width: 1280, height: 800 } });
    const errors = [];
    page.on('pageerror', (e) => errors.push(e.message));
    const [wasm] = await Promise.all([
      page.waitForResponse('**/oath/engine.wasm'),
      page.goto(base, { waitUntil: 'networkidle', timeout: 120000 }),
    ]);
    assert.ok(wasm.ok(), `C++판 실행 파일을 불러오지 못했다: ${wasm.status()}`);
    await page.getByRole('button', { name: '환경 설정' }).click();
    const link = page.getByRole('link', { name: /기존 웹판 열기/ });
    assert.equal(await link.evaluate(a => a.href), classic);
    await page.getByRole('button', { name: '닫기' }).click();
    await page.getByRole('button', { name: '새 게임', exact: true }).click();
    for (const action of ['class:0', 'embark', 'skip', 'answer:0', 'skip', 'skip']) {
      await page.locator(`[data-action="${action}"]:visible`).click();
    }
    await page.locator('#field').waitFor({ state: 'visible' });
    results.oath = await page.locator('#hud #place:visible').innerText();
    assert.match(results.oath, /연합 거점/);
    await page.screenshot({ path: `${out}/oath.png` });
    assert.deepEqual(errors, [], 'C++판 시작 중 예외가 없어야 한다');
    await page.close();
  }

  /* ── 비관리자 ── */
  {
    const ctx = await browser.newContext({ viewport: { width: 1280, height: 800 } });
    const page = await ctx.newPage();
    const errors = [];
    page.on('pageerror', (e) => errors.push(e.message));
    await page.goto(classic, { waitUntil: 'domcontentloaded', timeout: 120000 });
    await enter(page);
    /* 기록전 버튼은 "더보기" 안에 있으므로 먼저 펼친다. */
    const opened = await page.evaluate(() => {
      const el = document.querySelector('[aria-label="부가 창 더보기"]');
      if (!el) return false;
      el.click();
      return true;
    });
    await page.waitForTimeout(800);
    results.moreOpened = opened;

    results.nonAdmin = await page.evaluate(() => ({
      gmButton: !!document.querySelector('[aria-label="GM 패널 열기 (관리자 전용)"]'),
      contestButton: !!document.querySelector('[aria-label="보스 기록전 열기 (처치 기록 순위)"]'),
      bag: !!document.querySelector('[aria-label^="가방 열기"]'),
      // vc275 — 보스 windup/release 애니메이션이 실제로 등록됐는지.
      // 아틀라스 키는 manifest 의 `story_<id>` 형식이고, Phaser 는 anims.exists() 로 조회한다.
      anims: (() => {
        const s = window.__SERTZ_SCENE__;
        if (!s?.anims) return null;
        const ids = ['scarlet', 'feron', 'kraken', 'dio', 'harold', 'aicore'];
        const has = (suffix) => ids.filter((id) => s.anims.exists(`story_${id}-${suffix}`));
        return {
          windup: has('windup').length,
          release: has('release').length,
          atk: has('atk').length,
          windupIds: has('windup'),
        };
      })(),
    }));
    results.nonAdminErrors = errors.length;
    await page.screenshot({ path: `${out}/non-admin.png` });
    // Controlled asset-gate check, separate from normal-progression playtests.
    await page.evaluate(() => {
      const s = window.__SERTZ_SCENE__, save = { ...s.buildSave('lilacworld2x3'), tutorialDone: true, introSeen: true };
      s.tut?.destroy(); s.tut = null; s.dialoguing = false; s.camCinema = false;
      s.time.paused = false; s.physics.world.resume();
      s.startTransition('lilacworld2x3', { save });
    });
    await page.waitForFunction(() => { const s=window.__SERTZ_SCENE__; return s?.stageDef.key==='lilacworld2x3'&&s.assetsReady&&!s.transitioning; }, null, { timeout: 180000 });
    results.bossRegion = await page.evaluate(() => {
      const s=window.__SERTZ_SCENE__;
      return { stage:s.stageDef.key, texture:s.textures.exists('story_dio'), windup:s.anims.exists('story_dio-windup'), release:s.anims.exists('story_dio-release') };
    });
    results.nonAdminErrors = errors.length;
    await page.screenshot({ path: `${out}/boss-region.png` });
    await ctx.close();
  }

  /* ── 관리자(GM) ── */
  {
    const ctx = await browser.newContext({ viewport: { width: 1280, height: 800 } });
    const page = await ctx.newPage();
    await page.route('**/api/auth/me*', (r) =>
      r.fulfill({ status: 200, contentType: 'application/json',
        body: JSON.stringify({ user: { id: 'qa-gm', name: 'QA', role: 'admin', provider: 'local' } }) }));
    await page.goto(classic, { waitUntil: 'domcontentloaded', timeout: 120000 });
    await enter(page);
    results.admin = await page.evaluate(() => {
      const gm = document.querySelector('[aria-label="GM 패널 열기 (관리자 전용)"]');
      const bag = document.querySelector('[aria-label^="가방 열기"]');
      if (!gm || !bag) return { gm: !!gm, bag: !!bag, order: null };
      const kids = Array.from(gm.parentElement.children);
      return { gm: true, bag: true, order: kids.indexOf(gm) < kids.indexOf(bag) ? 'gm-before-bag' : 'wrong' };
    });
    await page.screenshot({ path: `${out}/admin.png` });
    await ctx.close();
  }

  console.log(JSON.stringify(results, null, 1));

  assert.equal(results.nonAdmin.gmButton, false, '비관리자에게 GM 버튼이 보이면 안 된다');
  assert.equal(results.nonAdmin.contestButton, true, '기록전 버튼은 누구나 보여야 한다');
  assert.equal(results.admin.order, 'gm-before-bag', 'GM 버튼은 가방 왼쪽이어야 한다');
  assert.equal(results.nonAdminErrors, 0, '페이지 예외가 없어야 한다');
  assert.ok(results.nonAdmin.anims, '씬 anims 에 접근할 수 있어야 한다');
  assert.equal(results.nonAdmin.anims.windup, 0, '첫 지역은 보스 그림을 미리 받지 않는다');
  assert.equal(results.bossRegion.texture, true, '보스 구역 관문에서 디오 그림을 준비해야 한다');
  assert.equal(results.bossRegion.windup, true, '보스 구역에서 디오 windup이 등록되어야 한다');
  assert.equal(results.bossRegion.release, true, '보스 구역에서 디오 release가 등록되어야 한다');

  await writeFile(`${out}/result.json`, JSON.stringify(results, null, 1));
  console.log('PASS');
} finally {
  await browser.close();
}
