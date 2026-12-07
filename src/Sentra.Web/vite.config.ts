/// <reference types="vitest/config" />
import react from '@vitejs/plugin-react';
import { defineConfig } from 'vite';

// The Aspire host hands over the addresses of the two APIs. Started alone, the app expects them on fixed ports.
const ingestionApi = process.env.INGESTION_HTTP ?? 'http://localhost:5101';
const analystApi = process.env.ANALYST_HTTP ?? 'http://localhost:5102';

const withoutPrefix = (prefix: string) => (path: string) => path.slice(prefix.length);

// The browser talks to this server only, which passes the calls on: one origin, so no CORS.
export default defineConfig({
  plugins: [react()],
  server: {
    port: Number(process.env.PORT ?? 5173),
    proxy: {
      '/api/ingestion': { target: ingestionApi, changeOrigin: true, rewrite: withoutPrefix('/api/ingestion') },
      '/api/analyst': { target: analystApi, changeOrigin: true, ws: true, rewrite: withoutPrefix('/api/analyst') },
    },
  },
  test: {
    environment: 'jsdom',
    globals: true,
    setupFiles: ['./src/test-setup.ts'],

  },
});
