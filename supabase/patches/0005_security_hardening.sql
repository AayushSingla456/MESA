-- MESA — patch 0005: restrict authenticated business data to staff/owners.
-- Apply after patches 0002–0004.

drop policy if exists "auth_select_orders" on public.orders;
create policy "staff_select_orders" on public.orders
  for select to authenticated
  using (public.app_role() in ('staff', 'owner'));

drop policy if exists "auth_select_order_items" on public.order_items;
create policy "staff_select_order_items" on public.order_items
  for select to authenticated
  using (
    public.app_role() in ('staff', 'owner')
    and exists (select 1 from public.orders o where o.id = order_id)
  );

drop policy if exists "auth_select_events" on public.order_events;
create policy "staff_select_events" on public.order_events
  for select to authenticated
  using (
    public.app_role() in ('staff', 'owner')
    and exists (select 1 from public.orders o where o.id = order_id)
  );

drop policy if exists "auth_read_customer" on public.customers;
create policy "staff_read_customers" on public.customers
  for select to authenticated
  using (public.app_role() in ('staff', 'owner'));
