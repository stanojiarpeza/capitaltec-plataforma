import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react-swc'

// En desarrollo, /api se reenvía a la API .NET: la cookie de sesión queda en el mismo origen
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: { '/api': 'http://localhost:5080' },
  },
  css: {
    preprocessorOptions: {
      scss: {
        quietDeps: true,
        silenceDeprecations: ['import', 'mixed-decls', 'color-functions', 'global-builtin'],
      },
    },
  },
})
