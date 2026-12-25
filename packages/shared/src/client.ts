// MESA — Supabase client factory + typed table helpers
import { createClient, type SupabaseClient } from "@supabase/supabase-js";
import type {
  Location, MenuCategory, MenuItem, DiningTable, Customer,
  Order, OrderItem, OrderEvent, PlaceOrderRequest, PlaceOrderResult,
} from "./types";

export type MesaClient = SupabaseClient & { mesa: MesaApi };

export interface MesaApi {
  getMenu(locationId: string): Promise<{ categories: MenuCategory[]; items: MenuItem[] }>;
  getTables(locationId: string): Promise<DiningTable[]>;
  getOrders(locationId: string, opts?: { status?: string }): Promise<(Order & { items?: OrderItem[] })[]>;
  placeOrder(req: PlaceOrderRequest): Promise<PlaceOrderResult>;
}

function buildApi(client: SupabaseClient): MesaApi {
  return {
    async getMenu(locationId) {
      const [{ data: categories }, { data: items }] = await Promise.all([
        client.from("menu_categories").select("*").eq("location_id", locationId).order("sort_order"),
        client.from("menu_items").select("*").eq("location_id", locationId),
      ]);
      return { categories: categories ?? [], items: items ?? [] };
    },
    async getTables(locationId) {
      const { data } = await client.from("dining_tables").select("*").eq("location_id", locationId);
      return (data ?? []) as DiningTable[];
    },
    async getOrders(locationId, opts) {
      let q = client.from("orders").select("*, order_items(*)").eq("location_id", locationId);
      if (opts?.status) q = q.eq("status", opts.status);
      const { data } = await q;
      return (data ?? []) as (Order & { items?: OrderItem[] })[];
    },
    async placeOrder(req) {
      // server-side pricing + totals via edge function; falls back to direct
      // PostgREST insert when the function is not deployed (local dev).
      const { data, error } = await client.functions.invoke("place-order", { body: req });
      if (error && (error as any).status !== 404) throw new Error((error as any).message ?? String(error));
      if (data && "orderId" in data) return data as PlaceOrderResult;

      // fallback path (function not deployed yet): direct insert
      const { data: location } = await client
        .from("locations").select("id").eq("slug", req.locationSlug).single();
      if (!location) throw new Error("unknown location");
      const { data: itemRows } = await client
        .from("menu_items").select("id, name, price, available")
        .in("id", req.items.map((i) => i.id));
      const price = new Map((itemRows ?? []).map((r) => [r.id, Number(r.price)]));
      const name = new Map((itemRows ?? []).map((r) => [r.id, r.name]));
      const subtotal = req.items.reduce((s, i) => s + (price.get(i.id) ?? 0) * i.qty, 0);
      const { data: order, error: oErr } = await client
        .from("orders").insert({
          location_id: location.id,
          source: "mobile",
          status: "pending",
          subtotal: subtotal.toFixed(2),
          total: (subtotal * 1.1).toFixed(2),
        }).select("id").single();
      if (oErr || !order) throw new Error(oErr?.message ?? "order insert failed");
      await client.from("order_items").insert(
        req.items.map((i) => ({
          order_id: order.id,
          menu_item_id: i.id,
          item_name: name.get(i.id),
          unit_price: price.get(i.id),
          qty: i.qty,
        })),
      );
      return { orderId: order.id, subtotal, total: Number((subtotal * 1.1).toFixed(2)) };
    },
  };
}

export function createMesaClient(url: string, anonKey: string): MesaClient {
  const client = createClient(url, anonKey, {
    realtime: { params: { eventsPerSecond: 10 } },
  }) as SupabaseClient;
  const mesa = buildApi(client);
  return Object.assign(client, { mesa });
}

export { Location, Customer, Order, OrderItem, OrderEvent };
