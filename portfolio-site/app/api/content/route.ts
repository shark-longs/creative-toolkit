import { canEdit, mutationDenied } from "@/lib/editor-auth";
import { readContent, validateContent, writeContent } from "@/lib/portfolio-content";

export const dynamic = "force-dynamic";

export async function GET(request: Request) {
  try {
    return Response.json(
      { content: await readContent(), canEdit: canEdit(request) },
      { headers: { "Cache-Control": "no-store" } },
    );
  } catch (error) {
    console.error("Unable to read portfolio content", error);
    return Response.json({ error: "内容暂时无法读取。" }, { status: 503 });
  }
}

export async function PUT(request: Request) {
  const denied = mutationDenied(request);
  if (denied) return denied;
  if (request.headers.get("content-type")?.split(";")[0]?.toLowerCase() !== "application/json") {
    return Response.json({ error: "请使用 JSON 格式。" }, { status: 415 });
  }
  if (Number(request.headers.get("content-length")) > 120_000) {
    return Response.json({ error: "内容过大。" }, { status: 413 });
  }
  try {
    const body = await request.text();
    if (body.length > 120_000) {
      return Response.json({ error: "内容过大。" }, { status: 413 });
    }
    const payload: unknown = JSON.parse(body);
    if (!payload || typeof payload !== "object" || Array.isArray(payload) ||
      Object.keys(payload).length !== 1 || !("content" in payload) ||
      !validateContent(payload.content)) {
      return Response.json({ error: "编辑内容格式不正确。" }, { status: 400 });
    }
    await writeContent(payload.content);
    return Response.json({ content: payload.content, canEdit: true }, {
      headers: { "Cache-Control": "no-store" },
    });
  } catch (error) {
    if (error instanceof SyntaxError) {
      return Response.json({ error: "JSON 格式不正确。" }, { status: 400 });
    }
    console.error("Unable to save portfolio content", error);
    return Response.json({ error: "保存失败，请稍后重试。" }, { status: 503 });
  }
}
