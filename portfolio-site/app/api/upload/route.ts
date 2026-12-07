import { env } from "cloudflare:workers";
import { mutationDenied } from "@/lib/editor-auth";

const MAX_BYTES = 50 * 1024 * 1024;

type FileType = { kind: "image" | "video"; mime: string; extension: string };

function fileType(bytes: Uint8Array): FileType | null {
  const ascii = (from: number, to: number) => String.fromCharCode(...bytes.slice(from, to));
  if (bytes.length >= 3 && bytes[0] === 0xff && bytes[1] === 0xd8 && bytes[2] === 0xff) {
    return { kind: "image", mime: "image/jpeg", extension: "jpg" };
  }
  if (bytes.length >= 8 && bytes[0] === 0x89 && ascii(1, 4) === "PNG" &&
    bytes[4] === 0x0d && bytes[5] === 0x0a && bytes[6] === 0x1a && bytes[7] === 0x0a) {
    return { kind: "image", mime: "image/png", extension: "png" };
  }
  if (bytes.length >= 12 && ascii(0, 4) === "RIFF" && ascii(8, 12) === "WEBP") {
    return { kind: "image", mime: "image/webp", extension: "webp" };
  }
  if (bytes.length >= 12 && ascii(4, 8) === "ftyp" &&
    ["avif", "avis"].includes(ascii(8, 12))) {
    return { kind: "image", mime: "image/avif", extension: "avif" };
  }
  if (bytes.length >= 12 && ascii(4, 8) === "ftyp") {
    return { kind: "video", mime: "video/mp4", extension: "mp4" };
  }
  if (bytes.length >= 4 && bytes[0] === 0x1a && bytes[1] === 0x45 &&
    bytes[2] === 0xdf && bytes[3] === 0xa3) {
    return { kind: "video", mime: "video/webm", extension: "webm" };
  }
  return null;
}

async function prepareUpload(request: Request, expectedKind: "image" | "video"): Promise<{
  type: FileType | null;
  body: ReadableStream<Uint8Array> | null;
  exceeded: () => boolean;
}> {
  if (!request.body) return { type: null, body: null, exceeded: () => false };
  const reader = request.body.getReader();
  const initialChunks: Uint8Array[] = [];
  let initialSize = 0;

  // Inspect only the first bytes. Keep their original chunks to stream onward
  // without making a full in-memory copy of a video.
  while (initialSize < 12) {
    const { done, value } = await reader.read();
    if (done) break;
    initialSize += value.byteLength;
    if (initialSize > MAX_BYTES) {
      await reader.cancel();
      return { type: null, body: null, exceeded: () => true };
    }
    initialChunks.push(value);
  }
  const signature = new Uint8Array(Math.min(12, initialSize));
  let copied = 0;
  for (const chunk of initialChunks) {
    const count = Math.min(chunk.byteLength, signature.byteLength - copied);
    signature.set(chunk.subarray(0, count), copied);
    copied += count;
    if (copied === signature.byteLength) break;
  }
  const type = fileType(signature);
  if (!type || type.kind !== expectedKind) {
    await reader.cancel();
    return { type: null, body: null, exceeded: () => false };
  }

  let total = 0;
  let exceeded = false;
  const source = new ReadableStream<Uint8Array>({
    async pull(controller) {
      if (initialChunks.length) {
        controller.enqueue(initialChunks.shift()!);
        return;
      }
      const { done, value } = await reader.read();
      if (done) controller.close();
      else controller.enqueue(value);
    },
    cancel(reason) { return reader.cancel(reason); },
  });
  const body = source.pipeThrough(new TransformStream<Uint8Array, Uint8Array>({
    transform(chunk, controller) {
      total += chunk.byteLength;
      if (total > MAX_BYTES) {
        exceeded = true;
        throw new Error("Upload exceeds 50 MB");
      }
      controller.enqueue(chunk);
    },
  }));
  return { type, body, exceeded: () => exceeded };
}

export async function POST(request: Request) {
  const denied = mutationDenied(request);
  if (denied) return denied;
  const kind = new URL(request.url).searchParams.get("kind");
  if (kind !== "image" && kind !== "video") {
    return Response.json({ error: "请选择图片或视频。" }, { status: 400 });
  }
  const declaredLength = request.headers.get("content-length") ?? request.headers.get("x-upload-size");
  if (declaredLength === null) {
    return Response.json({ error: "上传文件需要包含 Content-Length。" }, { status: 411 });
  }
  if (!/^\d+$/.test(declaredLength) || !Number.isSafeInteger(Number(declaredLength))) {
    return Response.json({ error: "文件长度不正确。" }, { status: 400 });
  }
  const byteLength = Number(declaredLength);
  if (byteLength > MAX_BYTES) {
    return Response.json({ error: "文件不得超过 50 MB。" }, { status: 413 });
  }
  if (byteLength === 0) {
    return Response.json({ error: "文件为空。" }, { status: 400 });
  }
  if (!env.BUCKET) {
    console.error("R2 binding BUCKET is unavailable");
    return Response.json({ error: "媒体存储暂时不可用。" }, { status: 503 });
  }
  let exceeded = () => false;
  try {
    const upload = await prepareUpload(request, kind);
    exceeded = upload.exceeded;
    if (exceeded()) return Response.json({ error: "文件不得超过 50 MB。" }, { status: 413 });
    if (!upload.type || !upload.body) {
      return Response.json({ error: "请上传 JPG、PNG、WebP、AVIF、MP4 或 WebM 文件。" }, { status: 415 });
    }
    const key = `${crypto.randomUUID()}.${upload.type.extension}`;
    // R2 requires a known-length stream. FixedLengthStream preserves streaming
    // while asserting that the bytes received match the validated HTTP length.
    const fixed = new FixedLengthStream(byteLength);
    const transfer = upload.body.pipeTo(fixed.writable);
    const stored = env.BUCKET.put(key, fixed.readable, {
      httpMetadata: {
        contentType: upload.type.mime,
        cacheControl: "public, max-age=31536000, immutable",
      },
    });
    await Promise.all([transfer, stored]);
    return Response.json({ url: `/api/media/${key}` }, { status: 201 });
  } catch (error) {
    if (exceeded()) return Response.json({ error: "文件不得超过 50 MB。" }, { status: 413 });
    console.error("Unable to upload portfolio media", error);
    return Response.json({ error: "上传失败，请稍后重试。" }, { status: 503 });
  }
}
