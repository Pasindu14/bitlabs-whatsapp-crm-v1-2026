import { z } from "zod";

const envSchema = z.object({
  AUTH_SECRET: z.string().min(1, "AUTH_SECRET is required"),
  // Where THIS server reaches the API. On the VPS that's the internal Docker address (http://api:8080).
  API_URL: z.string().min(1, "API_URL is required").default("http://localhost:5000"),
  // Where the BROWSER reaches the API (SignalR hub). Defaults to API_URL when both are the same public URL.
  PUBLIC_API_URL: z.string().min(1).optional(),
});

const parsed = envSchema.safeParse(process.env);

if (!parsed.success) {
  console.error("❌ Invalid environment variables:", parsed.error.flatten().fieldErrors);
  throw new Error("Invalid environment variables");
}

export const env = {
  ...parsed.data,
  PUBLIC_API_URL: parsed.data.PUBLIC_API_URL ?? parsed.data.API_URL,
};
