import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

export default defineConfig({
  plugins: [react()],
  // Derlenen arayüzü API sunar; bu yüzden tek "dotnet run" yeterli.
  build: { outDir: '../Api/wwwroot', emptyOutDir: true },
  server: { port: 5173, proxy: { '/api': 'http://localhost:5080' } },
});
