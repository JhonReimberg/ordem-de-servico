import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

export default defineConfig({
  plugins: [react()],
  // /api na mesma origem: o cookie de login funciona sem CORS.
  server: { proxy: { '/api': 'http://localhost:5080' } },
})
