import { env } from "cloudflare:workers";

/** The Sites dispatcher supplies identity headers after ChatGPT sign-in. */
export function canEdit(request: Request): boolean {
  const configuredEmail = env.EDITOR_EMAIL?.trim().toLowerCase();
  const requestEmail = request.headers
    .get("oai-authenticated-user-email")
    ?.trim()
    .toLowerCase();
  const userId = request.headers.get("oai-authenticated-user-id");
  return Boolean(configuredEmail && requestEmail && userId && requestEmail === configuredEmail);
}

export function mutationDenied(request: Request): Response | null {
  if (!canEdit(request)) {
    return Response.json({ error: "仅站点所有者可以编辑。" }, { status: 403 });
  }

  // A foreign page must not be able to make the owner's browser write content.
  const origin = request.headers.get("origin");
  if (!origin || origin !== new URL(request.url).origin) {
    return Response.json({ error: "请求来源不匹配。" }, { status: 403 });
  }
  return null;
}
