/// <reference types="vitest/config" />
import { defineConfig } from "vite";
import { configDefaults } from "vitest/config";
import react from "@vitejs/plugin-react";
import tailwindcss from "@tailwindcss/vite";

export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    port: 5173,
    // The dev server proxies the API so the browser talks to one origin while you develop.
    // The CORS policy on the server is the belt to this braces: it still names this origin, so
    // the app also works when it is served from somewhere else and calls the API directly.
    proxy: {
      "/api": {
        target: process.env.ERP_API_URL ?? "http://localhost:5280",
        changeOrigin: true,
      },
    },
  },
  test: {
    environment: "jsdom",
    // The exercise component is left for a person to write, so its tests fail until they do.
    // Keeping them out of `npm test` means a red run always means a real regression; run them
    // on their own with `npm run test:exercise`.
    exclude: [...configDefaults.exclude, "src/components/AutoRefreshControl.test.tsx"],
    globals: true,
    setupFiles: ["./src/test/setup.ts"],
    css: true,
  },
});
