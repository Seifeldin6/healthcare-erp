import { fileURLToPath, URL } from 'node:url';
import { defineConfig } from 'vitest/config';
import { loadEnv } from 'vite';
import react from '@vitejs/plugin-react';

export default defineConfig(({ mode }) => {
  // Backend port (dev): the backend does NOT always run on 5000.
  // - Docker / production: port 5000 (Dockerfile, integration guide §1.1).
  // - Visual Studio F5 / `dotnet run --project Erp.Api`: port 5201 — the
  //   repo's own src/Erp.Api/Properties/launchSettings.json, "http" profile
  //   (applicationUrl http://localhost:5201, "https" adds 7225).
  // Set VITE_API_PROXY_TARGET in .env to match the backend you actually run
  // (see .env.example). The app itself keeps using the relative /api base
  // URL — only the dev-server proxy target changes.
  const apiProxyTarget =
    loadEnv(mode, process.cwd(), '').VITE_API_PROXY_TARGET?.trim() || 'http://localhost:5000';

  return {
    plugins: [react()],
    resolve: {
      alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) },
    },
    server: {
      proxy: {
        '/api': {
          target: apiProxyTarget,
          changeOrigin: true,
        },
        // SignalR hub: signalRService builds the hub URL from the page origin
        // when VITE_API_BASE_URL is relative, so without this entry the dev
        // server itself receives /hubs/* requests and the connection fails.
        // `ws: true` is required so the WebSocket upgrade is proxied to the
        // backend too. If the API runs elsewhere, set VITE_SIGNALR_HUB_URL
        // instead (see .env.example).
        '/hubs': {
          target: apiProxyTarget,
          changeOrigin: true,
          ws: true,
        },
      },
    },
    test: {
      // The jsdom + MUI integration suites are heavy; one worker keeps them deterministic on every machine.
      maxWorkers: 1,
      environment: 'jsdom',
      setupFiles: ['./src/test/setup.ts'],
      css: false,
      testTimeout: 15000,
    },
  };
});
