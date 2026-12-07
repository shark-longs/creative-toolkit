import { env } from "cloudflare:workers";

type Context = { params: Promise<{ key: string }> };
const keyPattern = /^[a-f0-9-]{36}\.(?:jpe?g|png|webp|avif|mp4|webm)$/;

function unsatisfiable(size: number) {
  return new Response(null, {
    status: 416,
    headers: { "Content-Range": `bytes */${size}`, "Accept-Ranges": "bytes" },
  });
}

function parseRange(header: string, size: number): { offset: number; length: number } | null {
  const match = /^bytes=(\d*)-(\d*)$/.exec(header.trim());
  if (!match || size === 0 || (!match[1] && !match[2])) return null;
  if (!match[1]) {
    const suffix = Number(match[2]);
    if (!Number.isSafeInteger(suffix) || suffix <= 0) return null;
    const length = Math.min(suffix, size);
    return { offset: size - length, length };
  }
  const offset = Number(match[1]);
  const end = match[2] ? Number(match[2]) : size - 1;
  if (!Number.isSafeInteger(offset) || !Number.isSafeInteger(end) ||
    offset >= size || end < offset) return null;
  return { offset, length: Math.min(end, size - 1) - offset + 1 };
}

async function respond(request: Request, context: Context, headOnly: boolean) {
  const { key } = await context.params;
  if (!keyPattern.test(key)) return new Response(null, { status: 404 });
  if (!env.BUCKET) {
    console.error("R2 binding BUCKET is unavailable");
    return new Response("Media unavailable", { status: 503 });
  }
  try {
    const rangeHeader = request.headers.get("range");
    const metadata = rangeHeader || headOnly ? await env.BUCKET.head(key) : null;
    if ((rangeHeader || headOnly) && !metadata) return new Response(null, { status: 404 });
    const range = rangeHeader && metadata ? parseRange(rangeHeader, metadata.size) : null;
    if (rangeHeader && !range) return unsatisfiable(metadata!.size);
    const object = headOnly ? null : await env.BUCKET.get(key, range ? { range } : undefined);
    if (!headOnly && !object) return new Response(null, { status: 404 });
    const source = headOnly ? metadata! : object!;
    const headers = new Headers();
    source.writeHttpMetadata(headers);
    headers.set("Accept-Ranges", "bytes");
    headers.set("Content-Length", String(range ? range.length : source.size));
    headers.set("Cache-Control", "public, max-age=31536000, immutable");
    headers.set("X-Content-Type-Options", "nosniff");
    if (range) {
      headers.set("Content-Range", `bytes ${range.offset}-${range.offset + range.length - 1}/${source.size}`);
    }
    return new Response(headOnly ? null : object!.body, {
      status: range ? 206 : 200,
      headers,
    });
  } catch (error) {
    console.error("Unable to read portfolio media", error);
    return new Response("Media unavailable", { status: 503 });
  }
}

export async function GET(request: Request, context: Context) {
  return respond(request, context, false);
}

export async function HEAD(request: Request, context: Context) {
  return respond(request, context, true);
}
