// The published page keeps its original HTML and motion code. Only saved overrides
// from the site's database replace text or media; drafts remain in this tab.
(() => {
  const editor = document.querySelector('.editor-panel');
  const menu = document.querySelector('.edit-menu');
  const triggers = [...document.querySelectorAll('.edit-trigger')];
  const status = editor.querySelector('.editor-status');
  const projectSelect = editor.querySelector('.editor-project-select');
  const projectTitle = editor.querySelector('.editor-project-title');
  const projectDetails = editor.querySelector('.editor-project-details');
  const projectPoster = editor.querySelector('.editor-project-poster');
  const projectVideoName = editor.querySelector('.editor-project-video-name');
  const openingPreview = editor.querySelector('.editor-opening-preview');
  const baseProjects = structuredClone(window.portfolioProjects);
  const defaultOpeningImage = './assets/real/labrador-pro.jpg';
  const baseCards = new Map([...document.querySelectorAll('[data-project]')].map((button) => {
    const video = button.querySelector('video');
    const image = button.querySelector('img');
    return [button, {
      video: video?.getAttribute('src'),
      poster: video?.getAttribute('poster') || image?.getAttribute('src'),
      heading: button.closest('article')?.querySelector('h3')?.textContent || '',
      meta: button.closest('article')?.querySelector('.showcase-card-meta span')?.textContent || ''
    }];
  }));
  // A replacement for the complete horizontal film still presents as two
  // different excerpts in the scroll showcase.
  document.querySelectorAll('.showcase-horizontal .showcase-card video').forEach((video, index) => {
    const segmentStart = () => index === 0 ? 0 : video.duration / 2;
    const segmentEnd = () => index === 0 ? video.duration / 2 : video.duration;
    video.addEventListener('loadedmetadata', () => {
      if (video.dataset.previewSegment === 'true' && Number.isFinite(video.duration)) video.currentTime = segmentStart();
    });
    video.addEventListener('timeupdate', () => {
      if (video.dataset.previewSegment !== 'true' || !Number.isFinite(video.duration)) return;
      if (video.currentTime >= segmentEnd() - .12) video.currentTime = segmentStart();
    });
    video.addEventListener('ended', () => {
      if (video.dataset.previewSegment !== 'true') return;
      video.currentTime = segmentStart();
      if (video.closest('.showcase-card.is-current')) video.play().catch(() => {});
    });
  });

  const fields = [
    { group: '开幕', key: 'brand', label: '展示姓名 / 品牌名', selector: '.wordmark', mode: 'brand' },
    { group: '开幕', key: 'introLeft', label: '开幕标题 · 左', selector: '.intro-title-left' },
    { group: '开幕', key: 'introRight', label: '开幕标题 · 右', selector: '.intro-title-right', index: 0 },
    { group: '开幕', key: 'introCaption', label: '开幕说明', selector: '.intro-bottom > span:first-child' },
    { group: '作品集', key: 'indexLine1', label: '主标题 · 第一行', selector: '#works-title', index: 0 },
    { group: '作品集', key: 'indexLine2', label: '主标题 · 中间行', selector: '#works-title em' },
    { group: '作品集', key: 'indexLine3', label: '主标题 · 最后一行', selector: '#works-title', index: 1 },
    { group: '作品集', key: 'indexDescription', label: '作品集介绍', selector: '.portfolio-index-intro p', multiline: true },
    { group: '作品集', key: 'verticalCategory', label: '竖屏分类标题', selector: '.category-vertical .category-copy strong' },
    { group: '作品集', key: 'verticalCategoryNote', label: '竖屏分类说明', selector: '.category-vertical .category-copy > span' },
    { group: '作品集', key: 'horizontalCategory', label: '横屏分类标题', selector: '.category-horizontal .category-copy strong' },
    { group: '作品集', key: 'horizontalCategoryNote', label: '横屏分类说明', selector: '.category-horizontal .category-copy > span' },
    { group: '作品集', key: 'verticalHeading', label: '竖屏章节 · 第一行', selector: '#vertical-title', index: 0 },
    { group: '作品集', key: 'verticalHeadingAccent', label: '竖屏章节 · 第二行', selector: '#vertical-title em' },
    { group: '作品集', key: 'verticalDescription', label: '竖屏章节说明', selector: '.showcase-vertical .showcase-copy p', multiline: true },
    { group: '作品集', key: 'horizontalHeading', label: '横屏章节 · 第一行', selector: '#horizontal-title', index: 0 },
    { group: '作品集', key: 'horizontalHeadingAccent', label: '横屏章节 · 第二行', selector: '#horizontal-title em' },
    { group: '作品集', key: 'horizontalDescription', label: '横屏章节说明', selector: '.showcase-horizontal .showcase-copy p', multiline: true },
    { group: '作品集', key: 'archiveHeading', label: '更多作品标题', selector: '#archive-title', index: 0 },
    { group: '作品集', key: 'archiveDescription', label: '更多作品说明', selector: '.archive-heading p', multiline: true },
    { group: '关于', key: 'aboutHeading1', label: '关于标题 · 第一行', selector: '#about-title', index: 0 },
    { group: '关于', key: 'aboutHeading2', label: '关于标题 · 第二行', selector: '#about-title', index: 1 },
    { group: '关于', key: 'aboutHeading3', label: '关于标题 · 第三行', selector: '#about-title', index: 2 },
    { group: '关于', key: 'aboutDescription', label: '个人简介', selector: '.about-grid > div > p:first-child', multiline: true },
    { group: '关于', key: 'aboutSecondary', label: '补充介绍', selector: '.about-secondary', multiline: true },
    { group: '关于', key: 'careerHeading', label: '工作经历引言', selector: '.experience-heading strong' },
    { group: '创作方式', key: 'processHeading', label: '创作方式标题 · 第一行', selector: '#process-title', index: 0 },
    { group: '创作方式', key: 'processHeadingAccent', label: '创作方式标题 · 第二行', selector: '#process-title em' },
    { group: '创作方式', key: 'processDescription', label: '创作方式介绍', selector: '.process-heading p', multiline: true },
    { group: '联系', key: 'contactHeading', label: '联系标题 · 第一行', selector: '#contact-title', index: 0 },
    { group: '联系', key: 'contactHeadingAccent', label: '联系标题 · 第二行', selector: '#contact-title em' },
    { group: '联系', key: 'contactDescription', label: '联系说明', selector: '.contact-section > p', multiline: true },
    { group: '联系', key: 'email', label: '联系邮箱', selector: '.contact-section .text-link', mode: 'email' }
  ];
  for (let i = 1; i <= 5; i++) fields.push({ group: '关于', key: `skill${i}`, label: `能力标签 ${i}`, selector: `.capabilities span:nth-child(${i})` });
  for (let i = 1; i <= 3; i++) {
    fields.push({ group: '关于', key: `career${i}Time`, label: `经历 ${i} · 时间`, selector: `.experience li:nth-child(${i}) time` });
    fields.push({ group: '关于', key: `career${i}Title`, label: `经历 ${i} · 公司`, selector: `.experience li:nth-child(${i}) h3` });
    fields.push({ group: '关于', key: `career${i}Description`, label: `经历 ${i} · 说明`, selector: `.experience li:nth-child(${i}) p`, multiline: true });
    fields.push({ group: '创作方式', key: `process${i}Title`, label: `步骤 ${i} · 标题`, selector: `.service-grid article:nth-child(${i}) h3` });
    fields.push({ group: '创作方式', key: `process${i}Description`, label: `步骤 ${i} · 说明`, selector: `.service-grid article:nth-child(${i}) p`, multiline: true });
  }

  const element = (field) => document.querySelector(field.selector);
  const directText = (node, index) => [...node.childNodes].filter((child) => child.nodeType === Node.TEXT_NODE)[index];
  const readField = (field) => {
    const node = element(field);
    if (field.mode === 'brand') return directText(node, 0).textContent.trim();
    if (field.mode === 'email') return directText(node, 0).textContent.trim();
    if (field.index !== undefined) return directText(node, field.index).textContent.trim();
    return node.textContent.trim();
  };
  const writeField = (field, value) => {
    const node = element(field);
    if (field.mode === 'brand') {
      directText(node, 0).textContent = value;
      directText(document.querySelector('.intro-topbar span:first-child'), 0).textContent = value;
      document.querySelector('.site-footer span:first-child').textContent = `${value} / VIDEO EDITOR`;
      node.setAttribute('aria-label', `${value}，返回顶部`);
      document.title = `${value} — 视频剪辑与创意影像`;
    } else if (field.mode === 'email') {
      directText(node, 0).textContent = `${value} `;
      node.href = `mailto:${value}`;
    } else if (field.index !== undefined) directText(node, field.index).textContent = value;
    else node.textContent = value;
  };
  const baseText = Object.fromEntries(fields.map((field) => [field.key, readField(field)]));
  const emptyContent = () => ({ text: {}, opening: { image: defaultOpeningImage }, projects: {} });
  const normalize = (raw) => ({
    text: raw?.text && typeof raw.text === 'object' ? { ...raw.text } : {},
    opening: { image: raw?.opening?.image || defaultOpeningImage },
    projects: raw?.projects && typeof raw.projects === 'object' ? structuredClone(raw.projects) : {}
  });
  let saved = emptyContent();
  let draft = emptyContent();
  let canEdit = false;
  let saving = false;
  let pendingOpening = null;
  const pendingProjects = {};
  let currentOpening = '';

  function projectData(id, content) { return { ...baseProjects[id], ...(content.projects[id] || {}) }; }
  function applyText(content) {
    fields.forEach((field) => writeField(field, typeof content.text[field.key] === 'string' ? content.text[field.key] : baseText[field.key]));
  }
  function applyOpening(content) {
    const image = content.opening.image || defaultOpeningImage;
    if (currentOpening === image) return;
    currentOpening = image;
    document.querySelector('.intro-image').style.backgroundImage = `linear-gradient(90deg,#090c0a40,#0000 40%,#070b0a30),url("${image}")`;
    openingPreview.src = image;
  }
  function applyProjects(content) {
    let mediaChanged = false;
    Object.keys(baseProjects).forEach((id) => {
      const data = projectData(id, content);
      Object.assign(window.portfolioProjects[id], data);
      document.querySelectorAll(`[data-project="${id}"]`).forEach((button) => {
        const original = baseCards.get(button);
        const article = button.closest('article');
        const video = button.querySelector('video');
        const image = button.querySelector('img');
        const desiredVideo = content.projects[id]?.video || original.video;
        const desiredPoster = content.projects[id]?.poster || original.poster;
        if (video && id === 'labrador' && article?.closest('.showcase-horizontal')) {
          const segmented = Boolean(content.projects[id]?.video);
          video.dataset.previewSegment = String(segmented);
          video.loop = !segmented;
        }
        if (video && video.getAttribute('src') !== desiredVideo) { video.setAttribute('src', desiredVideo); mediaChanged = true; }
        if (video && video.getAttribute('poster') !== desiredPoster) video.setAttribute('poster', desiredPoster);
        if (image && image.getAttribute('src') !== desiredPoster) image.setAttribute('src', desiredPoster);
        button.setAttribute('aria-label', `播放作品《${data.title}》`);
        const heading = article?.querySelector('h3');
        if (heading) heading.textContent = id === 'labrador' && article.closest('.showcase-horizontal') ? original.heading : data.title;
        const meta = article?.querySelector('.showcase-card-meta span');
        if (meta && id === 'labrador') meta.textContent = `${data.title} / 16:9`;
      });
    });
    document.querySelector('.category-vertical .category-image').style.backgroundImage = `url("${projectData('tent', content).poster}")`;
    document.querySelector('.category-horizontal .category-image').style.backgroundImage = `url("${projectData('labrador', content).poster}")`;
    if (mediaChanged) window.portfolioRefreshMedia();
  }
  function applyContent(content) { applyText(content); applyOpening(content); applyProjects(content); }

  function showStatus(message, isError = false) {
    status.textContent = message;
    status.classList.toggle('is-error', isError);
  }
  function renderTextFields() {
    const container = editor.querySelector('.editor-text-fields');
    container.replaceChildren();
    const groups = [...new Set(fields.map((field) => field.group))];
    groups.forEach((groupName) => {
      const group = document.createElement('div');
      group.className = 'editor-group';
      const heading = document.createElement('h3');
      heading.textContent = groupName;
      group.append(heading);
      fields.filter((field) => field.group === groupName).forEach((field) => {
        const label = document.createElement('label');
        label.className = 'editor-field';
        label.append(document.createTextNode(field.label));
        const input = field.multiline ? document.createElement('textarea') : document.createElement('input');
        if (field.multiline) input.rows = 3;
        else input.type = field.mode === 'email' ? 'email' : 'text';
        input.maxLength = field.multiline ? 1200 : 160;
        input.value = typeof draft.text[field.key] === 'string' ? draft.text[field.key] : baseText[field.key];
        input.disabled = !canEdit;
        input.addEventListener('input', () => {
          draft.text[field.key] = input.value;
          applyText(draft);
          showStatus('有未保存的文字更改');
        });
        label.append(input);
        group.append(label);
      });
      container.append(group);
    });
  }
  function renderProjectForm() {
    const id = projectSelect.value;
    const data = projectData(id, draft);
    projectTitle.value = data.title;
    projectDetails.value = data.details;
    projectPoster.src = data.poster;
    projectVideoName.textContent = [
      pendingProjects[id]?.video ? `待上传视频：${pendingProjects[id].video.file.name}` : `当前视频：${new URL(data.video, location.href).pathname.split('/').pop()}`,
      pendingProjects[id]?.poster ? `待上传封面：${pendingProjects[id].poster.file.name}` : ''
    ].filter(Boolean).join(' / ');
    editor.querySelector('.editor-video-file').value = '';
    editor.querySelector('.editor-poster-file').value = '';
  }
  function renderEditor() {
    renderTextFields();
    projectSelect.replaceChildren(...Object.keys(baseProjects).map((id) => {
      const option = document.createElement('option');
      option.value = id;
      option.textContent = projectData(id, draft).title;
      return option;
    }));
    projectSelect.value = projectSelect.dataset.selected && baseProjects[projectSelect.dataset.selected] ? projectSelect.dataset.selected : Object.keys(baseProjects)[0];
    renderProjectForm();
    openingPreview.src = draft.opening.image;
    editor.querySelectorAll('input, textarea, select').forEach((input) => { input.disabled = !canEdit || saving; });
    editor.querySelector('.editor-save').disabled = !canEdit || saving;
    editor.querySelectorAll('[data-editor-tab], .editor-discard').forEach((button) => { button.disabled = saving; });
  }

  function setMenu(open) {
    menu.hidden = !open;
    triggers.forEach((button) => button.setAttribute('aria-expanded', String(open)));
  }
  function closeEditor() {
    editor.hidden = true;
    triggers.find((button) => button.getClientRects().length)?.focus();
  }
  function openEditor() {
    setMenu(false);
    window.portfolioDebug.close();
    document.querySelector('.mobile-menu').open = false;
    editor.hidden = false;
    renderEditor();
    editor.querySelector('.editor-close').focus();
    if (!canEdit) showStatus('编辑权限尚未验证，请稍候或刷新页面。', true);
  }
  triggers.forEach((button) => button.addEventListener('click', () => setMenu(menu.hidden)));
  menu.querySelector('[data-edit-open="content"]').addEventListener('click', openEditor);
  menu.querySelector('[data-edit-open="debug"]').addEventListener('click', () => {
    setMenu(false);
    editor.hidden = true;
    window.portfolioDebug.open();
  });
  editor.querySelector('.editor-close').addEventListener('click', closeEditor);
  document.addEventListener('click', (event) => {
    if (!menu.hidden && !menu.contains(event.target) && !triggers.some((button) => button.contains(event.target))) setMenu(false);
  });
  document.addEventListener('keydown', (event) => {
    if (event.key !== 'Escape') return;
    if (!menu.hidden) setMenu(false);
    else if (!editor.hidden && !document.querySelector('.project-dialog').open) closeEditor();
  });
  editor.querySelectorAll('[data-editor-tab]').forEach((button) => button.addEventListener('click', () => {
    const tab = button.dataset.editorTab;
    editor.querySelectorAll('[data-editor-tab]').forEach((item) => item.setAttribute('aria-selected', String(item === button)));
    editor.querySelectorAll('[data-editor-page]').forEach((page) => { page.hidden = page.dataset.editorPage !== tab; });
  }));
  projectSelect.addEventListener('change', () => { projectSelect.dataset.selected = projectSelect.value; renderProjectForm(); });
  projectTitle.addEventListener('input', () => {
    const id = projectSelect.value;
    draft.projects[id] = { ...projectData(id, draft), title: projectTitle.value };
    applyProjects(draft);
    projectSelect.selectedOptions[0].textContent = projectTitle.value || baseProjects[id].title;
    showStatus('有未保存的作品更改');
  });
  projectDetails.addEventListener('input', () => {
    const id = projectSelect.value;
    draft.projects[id] = { ...projectData(id, draft), details: projectDetails.value };
    showStatus('有未保存的作品更改');
  });

  function chosenFile(input, kind, id) {
    const file = input.files?.[0];
    if (!file) return;
    const image = kind !== 'video';
    const validType = image ? ['image/jpeg', 'image/png', 'image/webp'].includes(file.type) : file.type === 'video/mp4';
    const limit = image ? 10 * 1024 * 1024 : 50 * 1024 * 1024;
    if (!validType || file.size > limit) {
      input.value = '';
      showStatus(image ? '请选择不超过 10 MB 的 JPG、PNG 或 WebP 图片。' : '请选择不超过 50 MB 的 MP4 视频。', true);
      return;
    }
    if (id) {
      pendingProjects[id] ||= {};
      if (pendingProjects[id][kind]) URL.revokeObjectURL(pendingProjects[id][kind].url);
      pendingProjects[id][kind] = { file, url: URL.createObjectURL(file) };
      draft.projects[id] = { ...projectData(id, draft), [kind]: pendingProjects[id][kind].url };
      applyProjects(draft);
      renderProjectForm();
    } else {
      if (pendingOpening) URL.revokeObjectURL(pendingOpening.url);
      pendingOpening = { file, url: URL.createObjectURL(file) };
      draft.opening.image = pendingOpening.url;
      applyOpening(draft);
    }
    showStatus('已加入待上传文件，点击「保存更改」后生效。');
  }
  editor.querySelector('.editor-video-file').addEventListener('change', (event) => chosenFile(event.target, 'video', projectSelect.value));
  editor.querySelector('.editor-poster-file').addEventListener('change', (event) => chosenFile(event.target, 'poster', projectSelect.value));
  editor.querySelector('.editor-opening-file').addEventListener('change', (event) => chosenFile(event.target, 'image'));
  function clearPending() {
    if (pendingOpening) URL.revokeObjectURL(pendingOpening.url);
    pendingOpening = null;
    Object.values(pendingProjects).forEach((items) => Object.values(items).forEach(({ url }) => URL.revokeObjectURL(url)));
    Object.keys(pendingProjects).forEach((id) => delete pendingProjects[id]);
    editor.querySelectorAll('input[type="file"]').forEach((input) => { input.value = ''; });
  }
  editor.querySelector('.editor-discard').addEventListener('click', () => {
    clearPending();
    draft = structuredClone(saved);
    applyContent(draft);
    renderEditor();
    showStatus('未保存的更改已撤销');
  });

  async function uploadFile(file, kind) {
    const response = await fetch(`/api/upload?kind=${kind}`, {
      method: 'POST',
      credentials: 'same-origin',
      headers: { 'content-type': file.type, 'x-upload-size': String(file.size) },
      body: file
    });
    const result = await response.json().catch(() => ({}));
    if (!response.ok || !result.url) throw new Error(result.error || `${file.name} 上传失败`);
    return result.url;
  }
  editor.querySelector('.editor-save').addEventListener('click', async () => {
    if (!canEdit || saving) { showStatus('当前账号没有保存权限或保存尚未完成。', true); return; }
    const email = draft.text.email ?? baseText.email;
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) { showStatus('请填写有效的联系邮箱。', true); return; }
    saving = true;
    editor.querySelectorAll('input, textarea, select, [data-editor-tab], .editor-discard, .editor-save').forEach((control) => { control.disabled = true; });
    try {
      const next = structuredClone(draft);
      let count = 0;
      const total = (pendingOpening ? 1 : 0) + Object.values(pendingProjects).reduce((sum, items) => sum + Object.keys(items).length, 0);
      if (pendingOpening) {
        showStatus(`正在上传文件 ${++count}/${total}…`);
        next.opening.image = await uploadFile(pendingOpening.file, 'image');
      }
      for (const [id, items] of Object.entries(pendingProjects)) {
        for (const [key, item] of Object.entries(items)) {
          showStatus(`正在上传文件 ${++count}/${total}…`);
          next.projects[id][key] = await uploadFile(item.file, key === 'video' ? 'video' : 'image');
        }
      }
      showStatus('正在保存内容…');
      const response = await fetch('/api/content', { method: 'PUT', credentials: 'same-origin', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ content: next }) });
      const result = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error(result.error || '保存失败，请稍后重试。');
      clearPending();
      saved = normalize(result.content || next);
      draft = structuredClone(saved);
      applyContent(saved);
      renderEditor();
      showStatus('已保存，刷新页面后仍会保留。');
    } catch (error) {
      showStatus(error instanceof Error ? error.message : '保存失败，请稍后重试。', true);
    } finally {
      saving = false;
      renderEditor();
    }
  });

  applyContent(saved);
  renderEditor();
  if (new URLSearchParams(location.search).get('edit') === '1') openEditor();
  fetch('/api/content', { cache: 'no-store', credentials: 'same-origin' }).then(async (response) => {
    if (!response.ok) throw new Error('站点内容暂时无法载入。');
    const result = await response.json();
    canEdit = result.canEdit === true;
    saved = normalize(result.content);
    draft = structuredClone(saved);
    applyContent(saved);
    renderEditor();
    if (!canEdit) showStatus('当前账号可以查看作品，但没有编辑权限。', true);
    else if (!editor.hidden) showStatus('已加载，可以开始编辑。');
  }).catch((error) => {
    canEdit = false;
    renderEditor();
    showStatus(error instanceof Error ? error.message : '站点内容暂时无法载入。', true);
  });
})();
