import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// Gjatë zhvillimit, /api përcillet te backend-i .NET (http://localhost:5080).
// `host: true` e bën serverin të arritshëm nga telefoni në të njëjtin rrjet (http://<IP-e-PC>:5173).
export default defineConfig({
  plugins: [react()],
  server: {
    host: true,
    port: 5173,
    proxy: {
      '/api': { target: 'http://localhost:5080', changeOrigin: true },
    },
  },
});
