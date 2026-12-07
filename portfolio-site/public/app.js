// 网站作品索引。横屏滚动场景的两个片段都打开同一支完整影片。
const projects = {
  tent: {
    title: '四季概念',
    details: 'AI 户外概念短片 · 9:16 · 15 秒。围绕帐篷与季节场景，以连续画面呈现户外生活的氛围。',
    video: './assets/real/tent-four-seasons.mp4',
    poster: './assets/real/tent-four-seasons.jpg'
  },
  flint916: {
    title: '产品 A',
    details: '产品 ASMR · 9:16 · 29 秒。以产品近景与声音节奏呈现 产品 A 的造型和细节。',
    video: './assets/real/flint-pro-916.mp4',
    poster: './assets/real/flint-pro-916.jpg'
  },
  labrador: {
    title: '宣传片 B · 预热片',
    details: '产品预热视频 · 16:9 · 19 秒。以骑行场景和运动镜头铺垫新品出场。',
    video: './assets/real/labrador-pro.mp4',
    poster: './assets/real/labrador-pro.jpg'
  },
  flint45: {
    title: '产品 A · 4:5 版本',
    details: '产品 ASMR · 4:5 · 29 秒。适配竖版画幅，保留产品特写与声音节奏。',
    video: './assets/real/flint-pro-45.mp4',
    poster: './assets/real/flint-pro-45.jpg'
  },
  mojiao916: {
    title: '产品 C · 9:16 版本',
    details: '产品 ASMR · 9:16 · 30 秒。以竖屏近景呈现产品 C 的外观与局部细节。',
    video: './assets/real/mojiao-916.mp4',
    poster: './assets/real/mojiao-916.jpg'
  },
  mojiao45: {
    title: '产品 C · 4:5 版本',
    details: '产品 ASMR · 4:5 · 30 秒。同一产品的另一种画幅，重点保留近景与材质画面。',
    video: './assets/real/mojiao-45.mp4',
    poster: './assets/real/mojiao-45.jpg'
  },
  vip45: {
    title: '产品 D',
    details: '产品预热视频 · 4:5 · 28 秒。围绕产品 D 的产品露出组织画面节奏。',
    video: './assets/real/vip-pro-45.mp4',
    poster: './assets/real/vip-pro-45.jpg'
  },
  color45: {
    title: '黑色还是橙色',
    details: '产品创意短片 · 4:5 · 精选 8 秒。通过黑色与橙色的并置，形成直接的选择主题。',
    video: './assets/real/orange-black-45.mp4',
    poster: './assets/real/orange-black-45.jpg'
  },
  aiMoto01: {
    title: '机车视觉实验 01',
    details: 'AI 概念影像 · 9:16 · 15 秒。以机车为主题的竖屏视觉实验。',
    video: './assets/real/ai-moto-01.mp4',
    poster: './assets/real/ai-moto-01.jpg'
  },
  aiMoto02: {
    title: '机车视觉实验 02',
    details: 'AI 概念影像 · 9:16 · 15 秒。延续机车主题，探索另一组画面与节奏。',
    video: './assets/real/ai-moto-02.mp4',
    poster: './assets/real/ai-moto-02.jpg'
  }
};
window.portfolioProjects = projects;

// A small spring renders intermediate frames between wheel events. All scenes still
// derive their destination from scroll position, so scrolling upward reverses them.
const introTrack = document.querySelector('.intro-track');
const introStage = document.querySelector('.intro-stage');
const introOrbit = document.querySelector('.intro-orbit');
const siteShell = document.querySelector('.site-shell');
const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)');
const clamp01 = (value) => Math.min(1, Math.max(0, value));
const debugDefaults = Object.freeze({ sceneEase: 105, wheelEase: 145, zoomTiming: 1, dissolveStart: .83, cardDepth: 1, pausePreviews: false, showGuides: false });
const debugLimits = { sceneEase: [30, 300], wheelEase: [50, 360], zoomTiming: [.5, 1.8], dissolveStart: [.7, .94], cardDepth: [0, 1.4] };
const debugSettings = { ...debugDefaults };
try {
  const saved = JSON.parse(localStorage.getItem('portfolio-debug-settings') || '{}');
  Object.entries(debugLimits).forEach(([key, [min, max]]) => {
    if (Number.isFinite(saved[key])) debugSettings[key] = Math.min(max, Math.max(min, saved[key]));
  });
  ['pausePreviews', 'showGuides'].forEach((key) => { if (typeof saved[key] === 'boolean') debugSettings[key] = saved[key]; });
} catch (_) { /* Private browsing may disable storage. The panel still works for this visit. */ }
document.body.classList.toggle('debug-guides', debugSettings.showGuides);
const easeRange = (start, end, value) => {
  const t = clamp01((value - start) / (end - start));
  return t * t * t * (t * (t * 6 - 15) + 10);
};
const showcases = [...document.querySelectorAll('[data-showcase]')].map((track) => ({
  track,
  stage: track.querySelector('.showcase-stage'),
  rail: track.querySelector('.showcase-rail'),
  cards: [...track.querySelectorAll('.showcase-card')],
  current: track.querySelector('.showcase-current'),
  axis: track.dataset.showcase,
  progress: 0,
  playingIndex: -1
}));
let introProgress = 0;
let animationFrame = 0;
let lastFrameTime = 0;
let initialized = false;

function readProgress(track) {
  const travel = Math.max(1, introTrack.offsetHeight - window.innerHeight);
  return clamp01(-track.getBoundingClientRect().top / (track === introTrack ? travel : Math.max(1, track.offsetHeight - window.innerHeight)));
}

function renderIntro(progress) {
  const leftIn = easeRange(.07, .31, progress);
  const rightIn = easeRange(.14, .38, progress);
  const left = leftIn * (1 - easeRange(.50, .70, progress));
  const right = rightIn * (1 - easeRange(.54, .73, progress));
  const zoom = Math.pow(easeRange(.36, .85, progress), debugSettings.zoomTiming);
  const coverScale = Math.hypot(window.innerWidth, window.innerHeight) * 1.18 / introOrbit.offsetWidth;
  introStage.style.setProperty('--intro-left-opacity', left.toFixed(4));
  introStage.style.setProperty('--intro-right-opacity', right.toFixed(4));
  introStage.style.setProperty('--intro-left-y', `${((1 - leftIn) * 42).toFixed(2)}px`);
  introStage.style.setProperty('--intro-right-y', `${((1 - rightIn) * 42).toFixed(2)}px`);
  introStage.style.setProperty('--intro-title-blur', `${((1 - Math.min(leftIn, rightIn)) * 10).toFixed(2)}px`);
  introStage.style.setProperty('--intro-scale', Math.pow(coverScale, zoom).toFixed(5));
  introStage.style.setProperty('--intro-chrome-opacity', (1 - easeRange(.31, .56, progress)).toFixed(4));
  const dissolve = easeRange(debugSettings.dissolveStart, 1, progress);
  introStage.style.setProperty('--intro-stage-opacity', (1 - dissolve).toFixed(4));
  siteShell.style.setProperty('--main-reveal-opacity', dissolve.toFixed(4));
}

function renderShowcase(scene) {
  const distance = scene.axis === 'horizontal'
    ? scene.cards[1].offsetLeft - scene.cards[0].offsetLeft
    : scene.cards[1].offsetTop - scene.cards[0].offsetTop;
  const travel = easeRange(0, 1, scene.progress);
  const offset = -distance * travel;
  scene.stage.style.setProperty(scene.axis === 'horizontal' ? '--rail-x' : '--rail-y', `${offset.toFixed(2)}px`);
  scene.stage.style.setProperty('--showcase-progress', scene.progress.toFixed(4));
  const nextIndex = scene.progress >= .5 ? 1 : 0;
  scene.current.textContent = String(nextIndex + 1).padStart(2, '0');
  scene.cards.forEach((card, index) => {
    const emphasis = 1 - Math.abs(scene.progress - index);
    const rotation = (scene.axis === 'horizontal'
      ? (index === 0 ? -76 * travel : 44 * (1 - travel))
      : (index === 0 ? -68 * travel : 30 * (1 - travel))) * debugSettings.cardDepth;
    card.style.setProperty('--card-rotate', `${rotation.toFixed(3)}deg`);
    card.style.setProperty('--card-opacity', (.62 + .38 * emphasis).toFixed(4));
    card.style.setProperty('--card-scale', (.93 + .07 * emphasis).toFixed(4));
    card.classList.toggle('is-current', index === nextIndex);
  });
  const rect = scene.track.getBoundingClientRect();
  const visible = rect.bottom > 0 && rect.top < window.innerHeight;
  const shouldPlay = visible && !reducedMotion.matches && !debugSettings.pausePreviews && !document.querySelector('.project-dialog').open ? nextIndex : -1;
  if (scene.playingIndex !== shouldPlay) {
    scene.cards.forEach((card, index) => {
      const video = card.querySelector('video');
      if (index === shouldPlay) video.play().catch(() => {});
      else video.pause();
    });
    scene.playingIndex = shouldPlay;
  }
}

function animate(time) {
  animationFrame = 0;
  const dt = Math.min(64, time - (lastFrameTime || time));
  lastFrameTime = time;
  const blend = initialized ? 1 - Math.exp(-dt / debugSettings.sceneEase) : 1;
  initialized = true;
  let moving = false;
  const introTarget = readProgress(introTrack);
  introProgress += (introTarget - introProgress) * blend;
  if (Math.abs(introTarget - introProgress) < .00008) introProgress = introTarget;
  else moving = true;
  if (!reducedMotion.matches) renderIntro(introProgress);
  showcases.forEach((scene) => {
    const target = readProgress(scene.track);
    scene.progress += (target - scene.progress) * blend;
    if (Math.abs(target - scene.progress) < .00008) scene.progress = target;
    else moving = true;
    if (!reducedMotion.matches) renderShowcase(scene);
  });
  if (moving) scheduleAnimation();
}

function scheduleAnimation() {
  if (!animationFrame) animationFrame = requestAnimationFrame(animate);
}

window.addEventListener('scroll', scheduleAnimation, { passive: true });
window.addEventListener('resize', scheduleAnimation);

// Desktop wheel movement glides toward a clamped destination. Touch scrolling,
// zoom gestures, keyboard navigation and reduced-motion preferences stay native.
let wheelFrame = 0;
let wheelTarget = 0;
let wheelPosition = 0;
let wheelLastTime = 0;
let wheelActive = false;

function stopWheel() {
  if (wheelFrame) cancelAnimationFrame(wheelFrame);
  wheelFrame = 0;
  wheelActive = false;
  document.documentElement.style.scrollBehavior = '';
}

function animateWheel(time) {
  wheelFrame = 0;
  const dt = Math.min(64, time - (wheelLastTime || time));
  wheelLastTime = time;
  wheelPosition += (wheelTarget - wheelPosition) * (1 - Math.exp(-dt / debugSettings.wheelEase));
  if (Math.abs(wheelTarget - wheelPosition) < .35) {
    wheelPosition = wheelTarget;
    wheelActive = false;
  }
  window.scrollTo(0, wheelPosition);
  if (wheelActive) wheelFrame = requestAnimationFrame(animateWheel);
  else stopWheel();
}

window.addEventListener('wheel', (event) => {
  if (event.target instanceof Element && event.target.closest('.debug-panel, .editor-panel, .edit-menu')) return;
  if (reducedMotion.matches || window.matchMedia('(pointer:coarse)').matches ||
      event.ctrlKey || event.metaKey || event.shiftKey ||
      document.querySelector('.project-dialog').open) return;
  event.preventDefault();
  if (!wheelActive) {
    wheelTarget = window.scrollY;
    wheelPosition = wheelTarget;
    wheelLastTime = 0;
    wheelActive = true;
    document.documentElement.style.scrollBehavior = 'auto';
  }
  const pixels = event.deltaY * (event.deltaMode === 1 ? 18 : event.deltaMode === 2 ? window.innerHeight : 1);
  const maxScroll = Math.max(0, document.documentElement.scrollHeight - window.innerHeight);
  wheelTarget = Math.min(maxScroll, Math.max(0, wheelTarget + pixels));
  if (!wheelFrame) wheelFrame = requestAnimationFrame(animateWheel);
}, { passive: false });

document.querySelectorAll('a[href^="#"]').forEach((link) => link.addEventListener('click', stopWheel));
const mobileMenu = document.querySelector('.mobile-menu');
mobileMenu.querySelectorAll('a[href^="#"]').forEach((link) => link.addEventListener('click', () => { mobileMenu.open = false; }));
document.addEventListener('click', (event) => {
  if (mobileMenu.open && !mobileMenu.contains(event.target)) mobileMenu.open = false;
});
const sectionLinks = [...document.querySelectorAll('.site-nav a[href^="#"]')];
const sectionTargets = sectionLinks.map((link) => document.querySelector(link.getAttribute('href')));
function updateNavigation() {
  const threshold = Math.max(110, window.innerHeight * .28);
  let active = -1;
  sectionTargets.forEach((section, index) => {
    if (section && section.getBoundingClientRect().top <= threshold) active = index;
  });
  sectionLinks.forEach((link, index) => {
    link.classList.toggle('is-active', index === active);
    if (index === active) link.setAttribute('aria-current', 'location');
    else link.removeAttribute('aria-current');
  });
}
window.addEventListener('scroll', updateNavigation, { passive: true });
window.addEventListener('resize', updateNavigation);
updateNavigation();
reducedMotion.addEventListener('change', () => {
  stopWheel();
  showcases.forEach((scene) => {
    scene.playingIndex = -1;
    scene.cards.forEach((card) => card.querySelector('video').pause());
  });
  scheduleAnimation();
});
scheduleAnimation();

const dialog = document.querySelector('.project-dialog');
const media = dialog.querySelector('.dialog-media');
const dialogTitle = dialog.querySelector('.dialog-details h2');
const dialogDetails = dialog.querySelector('.dialog-details p');

document.querySelectorAll('[data-project]').forEach((button) => {
  button.addEventListener('click', () => {
    const project = projects[button.dataset.project];
    if (!project) return;
    const video = document.createElement('video');
    video.src = project.video;
    video.poster = project.poster;
    video.controls = true;
    video.playsInline = true;
    video.autoplay = true;
    video.setAttribute('aria-label', project.title + '视频预览');
    media.replaceChildren(video);
    dialogTitle.textContent = project.title;
    dialogDetails.textContent = project.details;
    stopWheel();
    dialog.showModal();
    scheduleAnimation();
    video.play().catch(() => {});
  });
});

dialog.querySelector('.dialog-close').addEventListener('click', () => dialog.close());
dialog.addEventListener('click', (event) => { if (event.target === dialog) dialog.close(); });
dialog.addEventListener('close', () => {
  const video = media.querySelector('video');
  if (video) video.pause();
  media.replaceChildren();
  scheduleAnimation();
});

// Owner-side motion diagnostics. Settings live only in this browser and never alter the published defaults.
const debugPanel = document.querySelector('.debug-panel');
const debugClose = debugPanel.querySelector('.debug-close');
const debugFeedback = debugPanel.querySelector('.debug-feedback');
const debugErrors = [];
let debugTimer = 0;

function saveDebugSettings() {
  try { localStorage.setItem('portfolio-debug-settings', JSON.stringify(debugSettings)); } catch (_) { /* Session-only controls still work. */ }
}

function formatDebugValue(key, value) {
  if (key === 'sceneEase' || key === 'wheelEase') return `${value} ms`;
  if (key === 'zoomTiming') return `${Number(value).toFixed(2)}×`;
  return `${Math.round(value * 100)}%`;
}

function syncDebugControls() {
  debugPanel.querySelectorAll('[data-debug-setting]').forEach((input) => {
    const key = input.dataset.debugSetting;
    if (input.type === 'checkbox') input.checked = debugSettings[key];
    else {
      input.value = debugSettings[key];
      debugPanel.querySelector(`[data-debug-output="${key}"]`).textContent = formatDebugValue(key, debugSettings[key]);
    }
  });
}

function readDebugSnapshot() {
  const threshold = window.innerHeight * .34;
  let section = '开幕';
  [['作品集', '#works'], ['竖屏', '#vertical'], ['横屏', '#horizontal'], ['更多作品', '#archive'], ['关于', '#about'], ['创作方式', '#process'], ['联系', '#contact']].forEach(([label, selector]) => {
    if (document.querySelector(selector).getBoundingClientRect().top <= threshold) section = label;
  });
  const playing = [...document.querySelectorAll('.showcase-card video, .dialog-media video')].find((video) => !video.paused && !video.ended);
  const playingTitle = playing?.closest('.showcase-card')?.querySelector('h3')?.textContent || (dialog.open ? dialogTitle.textContent : '');
  return {
    section,
    scroll: Math.round(window.scrollY),
    intro: Math.round(introProgress * 100),
    vertical: Math.round(showcases[0].progress * 100),
    horizontal: Math.round(showcases[1].progress * 100),
    media: playing ? `播放中 · ${playingTitle}` : (debugSettings.pausePreviews ? '预览已暂停' : '未播放'),
    viewport: `${window.innerWidth} × ${window.innerHeight} / ${reducedMotion.matches ? '低动效' : '标准动效'}`,
    wheel: wheelActive ? `${Math.round(wheelTarget - wheelPosition)} px` : '静止'
  };
}

function updateDebugReadout() {
  if (debugPanel.hidden) return;
  const data = readDebugSnapshot();
  const values = { section: data.section, scroll: `${data.scroll} px`, intro: `${data.intro}%`, showcases: `${data.vertical}% / ${data.horizontal}%`, media: data.media, viewport: data.viewport, wheel: data.wheel };
  Object.entries(values).forEach(([key, value]) => { debugPanel.querySelector(`[data-debug-readout="${key}"]`).textContent = value; });
}

function setDebugOpen(open) {
  if (open) document.querySelector('.editor-panel').hidden = true;
  debugPanel.hidden = !open;
  if (open) {
    updateDebugReadout();
    debugTimer = window.setInterval(updateDebugReadout, 120);
    debugClose.focus();
  } else {
    window.clearInterval(debugTimer);
    debugTimer = 0;
    [...document.querySelectorAll('.edit-trigger')].find((button) => button.getClientRects().length)?.focus();
  }
}

function addDebugError(message) {
  debugErrors.unshift(String(message).slice(0, 180));
  debugErrors.length = Math.min(debugErrors.length, 5);
  const list = debugPanel.querySelector('.debug-errors');
  list.replaceChildren(...debugErrors.map((entry) => {
    const item = document.createElement('li');
    item.textContent = entry;
    return item;
  }));
}

syncDebugControls();
debugClose.addEventListener('click', () => setDebugOpen(false));
window.portfolioDebug = { open: () => setDebugOpen(true), close: () => setDebugOpen(false), isOpen: () => !debugPanel.hidden };
window.portfolioRefreshMedia = () => {
  showcases.forEach((scene) => {
    scene.playingIndex = -1;
    scene.cards.forEach((card) => card.querySelector('video').pause());
  });
  scheduleAnimation();
};
document.addEventListener('keydown', (event) => {
  if (event.key === 'Escape' && !debugPanel.hidden && !dialog.open) setDebugOpen(false);
  if (event.key.toLowerCase() !== 'd' || event.altKey || event.ctrlKey || event.metaKey || dialog.open) return;
  if (event.target instanceof Element && event.target.closest('input, textarea, select, [contenteditable]')) return;
  setDebugOpen(debugPanel.hidden);
});
debugPanel.querySelectorAll('[data-debug-setting]').forEach((input) => input.addEventListener('input', () => {
  const key = input.dataset.debugSetting;
  debugSettings[key] = input.type === 'checkbox' ? input.checked : Number(input.value);
  document.body.classList.toggle('debug-guides', debugSettings.showGuides);
  syncDebugControls();
  saveDebugSettings();
  scheduleAnimation();
  updateDebugReadout();
}));
debugPanel.querySelectorAll('[data-debug-jump]').forEach((button) => button.addEventListener('click', () => {
  stopWheel();
  document.querySelector(button.dataset.debugJump).scrollIntoView({ behavior: 'auto' });
  scheduleAnimation();
  updateDebugReadout();
}));
debugPanel.querySelector('[data-debug-action="reset"]').addEventListener('click', () => {
  Object.assign(debugSettings, debugDefaults);
  document.body.classList.remove('debug-guides');
  syncDebugControls();
  saveDebugSettings();
  scheduleAnimation();
  debugFeedback.textContent = '已恢复默认参数';
});
debugPanel.querySelector('[data-debug-action="copy"]').addEventListener('click', async () => {
  const data = readDebugSnapshot();
  const report = [`站点调试信息 · ${new Date().toLocaleString('zh-CN')}`, `页面: ${location.href}`, `区域: ${data.section}`, `滚动: ${data.scroll} px`, `进度: 开幕 ${data.intro}% / 竖屏 ${data.vertical}% / 横屏 ${data.horizontal}%`, `视频: ${data.media}`, `视口: ${data.viewport}`, `滚轮目标差: ${data.wheel}`, `参数: ${JSON.stringify(debugSettings)}`, `错误: ${debugErrors.length ? debugErrors.join(' | ') : '暂无'}`].join('\n');
  try {
    await navigator.clipboard.writeText(report);
    debugFeedback.textContent = '诊断信息已复制';
  } catch (_) {
    debugFeedback.textContent = '复制失败，请检查浏览器剪贴板权限';
  }
});
window.addEventListener('error', (event) => {
  if (event.target instanceof HTMLMediaElement) addDebugError(`视频加载失败：${event.target.currentSrc.split('/').pop() || '未知文件'}`);
  else if (event.message) addDebugError(event.message);
}, true);
window.addEventListener('unhandledrejection', (event) => addDebugError(event.reason?.message || event.reason || '未处理的异步错误'));
if (new URLSearchParams(location.search).get('debug') === '1') setDebugOpen(true);
