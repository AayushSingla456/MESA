-- MESA seed data — realistic single-location demo
-- Run after 0001_init.sql
\set loc '3f6a2b1c-0000-4000-8000-000000000001'
\set t1  '3f6a2b1c-0000-4000-8000-000000000011'
\set t2  '3f6a2b1c-0000-4000-8000-000000000012'
\set t3  '3f6a2b1c-0000-4000-8000-000000000013'
\set c1  '3f6a2b1c-0000-4000-8000-000000000101'
\set c2  '3f6a2b1c-0000-4000-8000-000000000102'
\set c3  '3f6a2b1c-0000-4000-8000-000000000103'
\set c4  '3f6a2b1c-0000-4000-8000-000000000104'
\set c5  '3f6a2b1c-0000-4000-8000-000000000105'
\set it_pizza_margherita '3f6a2b1c-0000-4000-8000-000000000201'
\set it_pizza_quattro    '3f6a2b1c-0000-4000-8000-000000000202'
\set it_pizza_diavola    '3f6a2b1c-0000-4000-8000-000000000203'
\set it_pasta_lobster    '3f6a2b1c-0000-4000-8000-000000000204'
\set it_pasta_cacio      '3f6a2b1c-0000-4000-8000-000000000205'
\set it_salad_caesar     '3f6a2b1c-0000-4000-8000-000000000206'
\set it_salad_burrata    '3f6a2b1c-0000-4000-8000-000000000207'
\set it_risotto_mush     '3f6a2b1c-0000-4000-8000-000000000208'
\set it_burger_classic   '3f6a2b1c-0000-4000-8000-000000000209'
\set it_burger_smash     '3f6a2b1c-0000-4000-8000-000000000210'
\set it_drink_lemonade   '3f6a2b1c-0000-4000-8000-000000000211'
\set it_drink_espresso   '3f6a2b1c-0000-4000-8000-000000000212'
\set it_drink_pinot      '3f6a2b1c-0000-4000-8000-000000000213'
\set it_dessert_tiramisu '3f6a2b1c-0000-4000-8000-000000000214'
\set it_dessert_panna    '3f6a2b1c-0000-4000-8000-000000000215'

-- location
insert into public.locations (id, name, slug, address) values
  (:loc, 'The Ember House', 'ember-house', '14 Alder Lane, Springfield');

-- categories
insert into public.menu_categories (id, location_id, name, sort_order) values
  (:c1, :loc, 'Pizzas', 1),
  (:c2, :loc, 'Pasta & Risotto', 2),
  (:c3, :loc, 'Salads', 3),
  (:c4, :loc, 'Burgers', 4),
  (:c5, :loc, 'Drinks', 5);

insert into public.menu_categories (id, location_id, name, sort_order) values
  ('3f6a2b1c-0000-4000-8000-000000000106', :loc, 'Desserts', 6);

-- menu items
insert into public.menu_items (id, location_id, category_id, name, description, price, available, image_url) values
  (:it_pizza_margherita, :loc, :c1, 'Margherita', 'San Marzano tomato, fior di latte, basil, olive oil', 9.50, true, null),
  (:it_pizza_quattro,    :loc, :c1, 'Quattro Formaggi', 'Mozzarella, gorgonzola, parmesan, pecorino on tomato', 11.00, true, null),
  (:it_pizza_diavola,    :loc, :c1, 'Diavola', 'Spicy salami, chili honey, fior di latte', 12.00, true, null),
  (:it_pasta_lobster,    :loc, :c2, 'Lobster Linguine', 'Butter-poached lobster tail, cherry tomato, bisque cream', 19.00, true, null),
  (:it_pasta_cacio,      :loc, :c2, 'Cacio e Pepe', 'Tonnarelli, pecorino romano, cracked black pepper', 13.00, true, null),
  (:it_salad_caesar,     :loc, :c3, 'Caesar', 'Little gem, sourdough croutons, parmesan, caesar dressing', 8.50, true, null),
  (:it_salad_burrata,    :loc, :c3, 'Burrata & Figs', 'Burrata, roasted figs, thyme, balsamic, toasted walnuts', 11.50, true, null),
  (:it_risotto_mush,     :loc, :c2, 'Wild Mushroom Risotto', 'Porcini, shiitake, carnaroli rice, aged parmesan', 14.50, false, null),
  (:it_burger_classic,   :loc, :c4, 'Classic Burger', 'Chargrilled beef, cheddar, pickles, house sauce, brioche', 12.50, true, null),
  (:it_burger_smash,     :loc, :c4, 'Double Smash', 'Two smashed patties, American cheese, caramelized onion', 14.00, true, null),
  (:it_drink_lemonade,   :loc, :c5, 'Blood Orange Lemonade', 'Blood orange, raw sugar, fresh mint', 4.50, true, null),
  (:it_drink_espresso,   :loc, :c5, 'Double Espresso', 'Single-origin Ethiopian blend', 3.00, true, null),
  (:it_drink_pinot,      :loc, :c5, 'Pinot Noir (glass)', 'Willamette Valley, 2022', 8.00, true, null),
  (:it_dessert_tiramisu, :loc, '3f6a2b1c-0000-4000-8000-000000000106', 'Tiramisu', 'Mascarpone, espresso-soaked savoiardi, cocoa', 7.00, true, null),
  (:it_dessert_panna,    :loc, '3f6a2b1c-0000-4000-8000-000000000106', 'Panna Cotta', 'Vanilla bean, berry compote', 6.50, true, null);

-- dining tables
insert into public.dining_tables (id, location_id, name, seats) values
  ('3f6a2b1c-0000-4000-8000-000000000301', :loc, 'Table 1', 2),
  ('3f6a2b1c-0000-4000-8000-000000000302', :loc, 'Table 2', 2),
  ('3f6a2b1c-0000-4000-8000-000000000303', :loc, 'Table 3', 4),
  ('3f6a2b1c-0000-4000-8000-000000000304', :loc, 'Table 4', 4),
  ('3f6a2b1c-0000-4000-8000-000000000305', :loc, 'Table 5', 4),
  ('3f6a2b1c-0000-4000-8000-000000000306', :loc, 'Table 6', 6),
  ('3f6a2b1c-0000-4000-8000-000000000307', :loc, 'Table 7', 8),
  ('3f6a2b1c-0000-4000-8000-000000000308', :loc, 'Table 8', 2);

-- demo customers (loyalty history for dashboard)
insert into public.customers (id, location_id, name, phone, loyalty_points) values
  ('3f6a2b1c-0000-4000-8000-000000000401', :loc, 'Ava Thompson',  '+1-555-0101', 80),
  ('3f6a2b1c-0000-4000-8000-000000000402', :loc, 'Liam Garcia',   '+1-555-0102', 45),
  ('3f6a2b1c-0000-4000-8000-000000000403', :loc, 'Noor Patel',    '+1-555-0103', 10);

-- sample live orders so the dashboard/POS demos have data on day one
insert into public.orders (id, location_id, source, table_id, customer_id, status, subtotal, total, notes) values
  ('3f6a2b1c-0000-4000-8000-000000000501', :loc, 'mobile', '3f6a2b1c-0000-4000-8000-000000000305', '3f6a2b1c-0000-4000-8000-000000000401', 'pending',   23.00, 25.30, 'Extra napkins please'),
  ('3f6a2b1c-0000-4000-8000-000000000502', :loc, 'pos',    '3f6a2b1c-0000-4000-8000-000000000303', '3f6a2b1c-0000-4000-8000-000000000402', 'preparing', 31.50, 34.65, null),
  ('3f6a2b1c-0000-4000-8000-000000000503', :loc, 'mobile', '3f6a2b1c-0000-4000-8000-000000000307', null,                          'ready',     56.00, 61.60, 'Anniversary - dessert on the house'),
  ('3f6a2b1c-0000-4000-8000-000000000504', :loc, 'pos',    '3f6a2b1c-0000-4000-8000-000000000301', null,                          'completed', 18.50, 20.35, null);

insert into public.order_items (order_id, menu_item_id, item_name, unit_price, qty) values
  ('3f6a2b1c-0000-4000-8000-000000000501', :it_pizza_margherita, 'Margherita', 9.50, 2),
  ('3f6a2b1c-0000-4000-8000-000000000501', :it_drink_lemonade,   'Blood Orange Lemonade', 4.50, 2),
  ('3f6a2b1c-0000-4000-8000-000000000502', :it_pasta_cacio,      'Cacio e Pepe', 13.00, 1),
  ('3f6a2b1c-0000-4000-8000-000000000502', :it_burger_classic,   'Classic Burger', 12.50, 1),
  ('3f6a2b1c-0000-4000-8000-000000000502', :it_drink_pinot,      'Pinot Noir (glass)', 8.00, 1),
  ('3f6a2b1c-0000-4000-8000-000000000503', :it_pasta_lobster,    'Lobster Linguine', 19.00, 2),
  ('3f6a2b1c-0000-4000-8000-000000000503', :it_dessert_tiramisu, 'Tiramisu', 7.00, 2),
  ('3f6a2b1c-0000-4000-8000-000000000503', :it_burger_smash,    'Double Smash', 14.00, 2),
  ('3f6a2b1c-0000-4000-8000-000000000503', :it_dessert_panna,    'Panna Cotta', 6.50, 1),
  ('3f6a2b1c-0000-4000-8000-000000000504', :it_salad_caesar,     'Caesar', 8.50, 1),
  ('3f6a2b1c-0000-4000-8000-000000000504', :it_drink_espresso,   'Double Espresso', 3.00, 2);

-- matching status events
insert into public.order_events (order_id, status, note) values
  ('3f6a2b1c-0000-4000-8000-000000000501', 'pending',   'Order placed via QR at Table 5'),
  ('3f6a2b1c-0000-4000-8000-000000000502', 'pending',   'Order placed at POS'),
  ('3f6a2b1c-0000-4000-8000-000000000502', 'preparing',  null),
  ('3f6a2b1c-0000-4000-8000-000000000503', 'pending',   'Order placed via QR at Table 7'),
  ('3f6a2b1c-0000-4000-8000-000000000503', 'preparing',  null),
  ('3f6a2b1c-0000-4000-8000-000000000503', 'ready',      'Sent to runner'),
  ('3f6a2b1c-0000-4000-8000-000000000504', 'pending',    'Order placed at POS'),
  ('3f6a2b1c-0000-4000-8000-000000000504', 'preparing',  null),
  ('3f6a2b1c-0000-4000-8000-000000000504', 'completed',  'Order closed');
