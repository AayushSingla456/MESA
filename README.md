# Mesa 🍽️

**F&B Business-in-a-Box** — one backend, three clients:
customers order on their phone, staff run the floor from a Windows POS,
owners watch everything live on a web dashboard.

Built as a portfolio-grade freelance flagship project.

## Products (one system, three surfaces)

| App | Stack | Audience |
|---|---|---|
| `apps/mobile` | Expo (React Native) | Customers — QR menu, ordering, live status, loyalty |
| `apps/dashboard` | Next.js (App Router) | Owners — live orders, tables, menu CRUD, revenue |
| `apps/pos` | WPF (.NET) | Staff — table grid, kitchen queue, out-of-stock, receipts |
| `supabase/` | Supabase (Postgres + RLS + Realtime + Auth + Edge Functions) | Shared backend |

## Design language

- Amber accent `#F59E0B → #EA580C`, Inter, 12px card radius
- Dark POS (`#1C1E24`), light mobile & dashboard
- Shared status chips: 🟡 pending · 🔵 preparing · 🟢 ready · ⚪ completed · 🔴 cancelled

## Getting started

### 1. Supabase backend
1. Create a project at [supabase.com](https://supabase.com)
2. Run `supabase/migrations/0001_init.sql` (SQL editor)
3. Run `supabase/seed.sql` for demo data (menu, tables, live orders)
4. Deploy the edge function:
   ```
   npx supabase functions deploy place-order
   ```
5. Create users with roles (SQL):
   ```sql
   -- owner + staff (set password, then login grants role via app_metadata)
   insert into auth.users (email, encrypted_password, raw_app_meta_data)
   values ('owner@mesa.dev', 'enc(ownerpass)', '{"role":"owner"}');
   ```
   (For quick local demos, use Supabase Auth UI / `supabase auth` CLI instead.)

### 2. Env vars
Each app reads from `.env.local` (dashboard & mobile):
```
NEXT_PUBLIC_SUPABASE_URL=...
NEXT_PUBLIC_SUPABASE_ANON_KEY=...
```

### 3. Run
```
npm install                     # root (workspaces)
npm run dev:dashboard          # web dashboard
npm run start --workspace mobile   # mobile (expo)
dotnet run --project apps/pos/MesaPos   # POS
```

## The hero flow

```
Customer scans QR at Table 5 → orders via mobile
 → POS kitchen queue: card appears live
 → staff: preparing → ready → served
 → customer sees live status + push
 → owner dashboard: revenue ticks up, table board updates
```

## Roadmap (v2)
Offline POS · multi-location reports · WhatsApp receipts · kitchen display · loyalty tiers
