# ClassDesk — Admin Web

React + Vite + TypeScript + Tailwind CSS v4 + React Router + TanStack Query + Recharts panel for Admin and Accountant workflows.

## Run in Development
1. Start the `.NET 11` backend API on `http://localhost:5000`:
   ```powershell
   cd ../backend
   dotnet run --project src/ClassDesk.Api --urls http://localhost:5000
   ```
2. Start Admin Web (`http://localhost:5173`, proxies `/api` and `/hubs` to `:5000`):
   ```powershell
   npm install
   npm run dev
   ```
3. Build for production:
   ```powershell
   npm run build
   ```
