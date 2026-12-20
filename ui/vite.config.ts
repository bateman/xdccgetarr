import path from 'path';
import { readdirSync } from 'fs';
import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';
import { patchCssModules } from 'vite-css-modules';

const src = path.resolve(import.meta.dirname, 'src');

// Imports are written from src, as in Sonarr: 'Components/Link/Button'
const srcAliases = Object.fromEntries(
  readdirSync(src, { withFileTypes: true })
    .filter((entry) => entry.isDirectory())
    .map((entry) => [entry.name, path.join(src, entry.name)])
);

export default defineConfig({
  plugins: [patchCssModules({ exportMode: 'default' }), react()],
  // relative: XG serves the UI below its URL base and writes it into the <base href>
  // of index.html, which every file is linked relative to
  base: './',
  resolve: { alias: srcAliases },
  css: { modules: { localsConvention: 'camelCaseOnly' } },
  build: {
    outDir: 'dist',
    emptyOutDir: true,
    sourcemap: false,
    chunkSizeWarningLimit: 1500,
  },
  server: {
    port: 5557,
    // `npm run dev` against a running XG: XG_URL=http://host:5556
    proxy: {
      '/api': process.env.XG_URL ?? 'http://localhost:5556',
      '/signalr': process.env.XG_URL ?? 'http://localhost:5556',
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['src/__tests__/setup.ts'],
    globals: true,
    css: { modules: { classNameStrategy: 'non-scoped' } },
  },
});
