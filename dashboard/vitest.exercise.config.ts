/// <reference types="vitest/config" />
import { defineConfig } from "vitest/config";
import react from "@vitejs/plugin-react";

/**
 * Runs only the component left for a person to write. Its tests are kept out of `npm test` so a
 * red run there always means a regression; this config is how you run them while you build it.
 *
 * Deliberately standalone rather than merged with vite.config.ts: mergeConfig concatenates the
 * two exclude lists instead of replacing one, which would keep excluding the very file this runs.
 */
export default defineConfig({
  plugins: [react()],
  test: {
    environment: "jsdom",
    globals: true,
    setupFiles: ["./src/test/setup.ts"],
    include: ["src/components/AutoRefreshControl.test.tsx"],
  },
});
