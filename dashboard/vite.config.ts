/// <reference types="vitest/config" />
import { defineConfig } from "vite";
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
    globals: true,
    setupFiles: ["./src/test/setup.ts"],
    css: true,
  },
});
