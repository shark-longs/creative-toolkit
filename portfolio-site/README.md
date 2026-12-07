# 示例创作者 · 视频剪辑与创意影像作品集

滚动驱动开场、竖屏横向卡片、横屏纵向卡片、作品档案、经历与联系页面。`public/assets/real/` 中的媒体是 FFmpeg 生成的测试图案；原作品视频与封面没有进入本仓库。页面中的姓名、公司和联系方式也是示例内容。

## 站内编辑

在右上角「编辑」菜单中打开「编辑内容」，可以修改页面文字、作品标题与说明、视频与封面，以及开幕圆形图片。选择文件后先在当前页面预览，点击「保存更改」才会上传到已配置的站点。作品视频限 MP4、50 MB；图片限 JPG、PNG、WebP、10 MB。菜单中的「动效调试」与 `D` 快捷键用于调整本机的动效参数。

文字和作品路径存储在 Sites D1，上传文件存储在 Sites R2。`EDITOR_EMAIL` 应设置为站点所有者的 ChatGPT 登录邮箱；后端仍会检查 Sites 转发的登录身份及同源请求。调试参数仅保存在当前浏览器。

## 源文件

- `legacy/index.html`：页面结构和编辑面板。
- `public/styles.css`：页面与面板样式。
- `public/app.js`：作品索引、滚动动效和视频预览。
- `public/editor.js`：编辑界面与保存流程。
- `app/api/`：内容保存、媒体上传和支持分段读取的视频接口。
- `drizzle/`：D1 数据表迁移。

设计参考资料留在本地 `references/`，不进入发布包。原始视频文件仍保留在用户提供的位置。

## 本地开发

安装依赖后运行 `node scripts/run-framework.mjs dev`。本地预览使用 `.dev.vars` 中的 `EDITOR_EMAIL=seedy@sites.test` 及开发签入；生产环境变量通过 Sites 设置，不提交到仓库。迁移需先应用到本地 D1。运行 `node scripts/run-framework.mjs build` 构建 Worker。
