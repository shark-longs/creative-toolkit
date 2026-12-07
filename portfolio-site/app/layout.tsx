import type { Metadata } from "next";
import "./globals.css";

export const metadata: Metadata = {
  title: "示例创作者 — 视频剪辑与创意影像",
  description: "示例创作者的视频剪辑与创意影像作品集。",
};

export default function RootLayout({
  children,
}: Readonly<{
  children: React.ReactNode;
}>) {
  return (
    <html lang="zh-CN">
      <body className="antialiased">{children}</body>
    </html>
  );
}
