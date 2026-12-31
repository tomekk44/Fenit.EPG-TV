import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  // While developing, the API runs separately (dotnet run --project TeleRadar.Api).
  // Keeping the host name lets the API send people back from Google to this address.
  server: { proxy: { '/api': { target: 'http://localhost:5288', changeOrigin: false } } },
})
