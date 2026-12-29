import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  // While developing, the API runs separately (dotnet run --project EPG4All.Api).
  server: { proxy: { '/api': 'http://localhost:5288' } },
})
