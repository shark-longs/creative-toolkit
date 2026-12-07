import { env } from "cloudflare:workers";

export type PortfolioContent = {
  text: Record<string, string>;
  opening: { image: string };
  projects: Record<string, {
    title: string;
    details: string;
    video: string;
    poster: string;
  }>;
};

const projectIds = new Set([
  "tent", "flint916", "labrador", "flint45", "mojiao916",
  "mojiao45", "vip45", "color45", "aiMoto01", "aiMoto02",
]);

const imagePath = /^(?:\.?\/assets\/[A-Za-z0-9/_-]+\.(?:jpe?g|png|webp|avif)|\/api\/media\/[a-f0-9-]+\.(?:jpe?g|png|webp|avif))$/i;
const videoPath = /^(?:\.?\/assets\/[A-Za-z0-9/_-]+\.(?:mp4|webm)|\/api\/media\/[a-f0-9-]+\.(?:mp4|webm))$/i;

export const emptyContent: PortfolioContent = {
  text: {},
  opening: { image: "" },
  projects: {},
};

function record(value: unknown): value is Record<string, unknown> {
  return Boolean(value && typeof value === "object" && !Array.isArray(value));
}

function allowedKeys(value: Record<string, unknown>, keys: string[]): boolean {
  return Object.keys(value).every((key) => keys.includes(key));
}

function stringWithin(value: unknown, max: number): value is string {
  return typeof value === "string" && value.length <= max;
}

function mediaPath(value: unknown, kind: "image" | "video"): value is string {
  return typeof value === "string" &&
    value.length <= 512 &&
    (value === "" || (kind === "image" ? imagePath : videoPath).test(value));
}

export function validateContent(value: unknown): value is PortfolioContent {
  if (!record(value) || !allowedKeys(value, ["text", "opening", "projects"])) return false;
  const { text, opening, projects } = value;
  if (!record(text) || !record(opening) || !record(projects)) return false;
  if (!allowedKeys(opening, ["image"]) || !mediaPath(opening.image, "image")) return false;

  const textEntries = Object.entries(text);
  if (textEntries.length > 100 || textEntries.some(([key, item]) =>
    !/^[A-Za-z][A-Za-z0-9._-]{0,79}$/.test(key) || !stringWithin(item, 5000)
  )) return false;

  const projectEntries = Object.entries(projects);
  if (projectEntries.length > projectIds.size) return false;
  for (const [id, project] of projectEntries) {
    if (!projectIds.has(id) || !record(project) ||
      !allowedKeys(project, ["title", "details", "video", "poster"]) ||
      !stringWithin(project.title, 160) ||
      !stringWithin(project.details, 4000) ||
      !mediaPath(project.video, "video") ||
      !mediaPath(project.poster, "image")) return false;
  }
  return true;
}

function database(): D1Database {
  if (!env.DB) throw new Error("D1 binding DB is unavailable");
  return env.DB;
}

export async function readContent(): Promise<PortfolioContent> {
  const row = await database()
    .prepare("SELECT content_json FROM site_content WHERE id = 1")
    .first<{ content_json: string }>();
  if (!row) return emptyContent;
  const parsed: unknown = JSON.parse(row.content_json);
  if (!validateContent(parsed)) throw new Error("Stored portfolio content is invalid");
  return parsed;
}

export async function writeContent(content: PortfolioContent): Promise<void> {
  await database().prepare(
    "INSERT INTO site_content (id, content_json, updated_at) VALUES (1, ?, CURRENT_TIMESTAMP) " +
    "ON CONFLICT(id) DO UPDATE SET content_json = excluded.content_json, updated_at = CURRENT_TIMESTAMP"
  ).bind(JSON.stringify(content)).run();
}
