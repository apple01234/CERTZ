import Script from 'next/script';
import { preload } from 'react-dom';
import type { MouseEvent } from 'react';
import './oath.css';

// The browser can display the menu before React loads. Hand off that click to
// the same queue as client-side navigation; host.js detaches the early handler.
const earlyMenu = `document.currentScript.parentElement.onclick = function (event) {
  const button = event.target.closest('nav button:enabled');
  if (button) this.dataset.pending = button.dataset.action;
};`;

function queueFirstClick(event: MouseEvent<HTMLElement>) {
  const menu = event.currentTarget;
  if (menu.dataset.ready || !(event.target instanceof Element)) return;
  const button = event.target.closest<HTMLButtonElement>('nav button:enabled');
  if (!button?.dataset.action) return;
  event.stopPropagation();
  menu.dataset.pending = button.dataset.action;
}

export default function Oath() {
  preload('/oath/kingdom.webp', { as: 'image', fetchPriority: 'high' });
  preload('/oath/inscription.woff2', { as: 'font', type: 'font/woff2', crossOrigin: 'anonymous' });
  return <main id="oath" aria-label="SERTZ 기억의 서약">
    <div id="night" aria-hidden="true"><div id="petals" /></div>
    <section id="opening" aria-label="시작 메뉴" suppressHydrationWarning onClickCapture={queueFirstClick}>
      <script dangerouslySetInnerHTML={{ __html: earlyMenu }} />
      <div className="mast">
        <h1><span className="sr-only" translate="no">SERTZ</span><span>기억의 서약</span></h1>
        <nav aria-label="게임 메뉴">
          <button data-action="new" className="chosen">새 게임</button>
          <button data-action="continue" disabled>이어하기<small className="save-note" aria-hidden="true" /></button>
          <button data-action="settings">환경 설정</button>
          <button data-action="credits">제작진</button>
        </nav>
      </div>
      <p className="boot-note" role="status">모험을 준비하고 있어요…</p>
      <div className="key-guide"><span><kbd>↑</kbd><kbd>↓</kbd> 선택</span><span><kbd>Z</kbd> 결정</span><span><kbd>X</kbd> 취소</span></div>
    </section>
    <canvas id="field" aria-label="하루의 모험" hidden />
    <div id="hud" hidden />
    <div id="hotkeys" hidden />
    <div id="touch" hidden />
    <aside id="tools" aria-label="화면과 소리">
      <button data-action="sound" aria-label="소리 끄기" title="소리 끄기"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M2 9h4V7h2V5h2V3h2v18h-2v-2H8v-2H6v-2H2z"/><path className="waves" d="M14 8h2v2h2v4h-2v2h-2v-2h1v-4h-1zM17 4h2v2h2v3h2v6h-2v3h-2v2h-2v-2h2v-3h2V9h-2V6h-2z"/><path className="slash" d="M15 8h2v2h3V8h2v3h-2v2h2v3h-2v-2h-3v2h-2v-3h2v-2h-2z"/></svg></button>
      <button data-action="full" title="전체 화면" aria-label="전체 화면"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M2 3h8v2H5v5H2zm12 0h8v7h-3V5h-5zM2 14h3v5h5v2H2zm17 0h3v7h-8v-2h5z"/></svg></button>
    </aside>
    <div id="overlay" hidden />
    <div id="toast" role="status" aria-live="polite" hidden />
    <Script src="/oath/host.js" type="module" onError={() => {
      document.getElementById('boot-retry')?.removeAttribute('hidden');
    }} />
    <button id="boot-retry" hidden onClick={() => window.location.reload()}>게임을 불러오지 못했어요. 다시 시도</button>
  </main>;
}
