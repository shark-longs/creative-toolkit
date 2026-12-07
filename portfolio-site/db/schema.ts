import { integer, sqliteTable, text } from "drizzle-orm/sqlite-core";

// A single published document is enough for this portfolio editor. The
// structured media files live in R2; this row contains only URLs and copy.
export const siteContent = sqliteTable("site_content", {
  id: integer("id").primaryKey(),
  contentJson: text("content_json").notNull(),
  updatedAt: text("updated_at").notNull(),
});
