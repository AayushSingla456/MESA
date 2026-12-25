"use client";

import { motion, AnimatePresence } from "framer-motion";
import { SPRING } from "@/lib/motion";
import OrderCard from "./OrderCard";
import type { Order, OrderItem } from "mesa-shared";

export type LiveOrder = Order & { items?: OrderItem[] };

const COLUMNS: { status: LiveOrder["status"]; title: string; accent: string }[] = [
  { status: "pending", title: "Pending", accent: "#F59E0B" },
  { status: "preparing", title: "Preparing", accent: "#3B82F6" },
  { status: "ready", title: "Ready to serve", accent: "#22C55E" },
];

export default function LiveBoard({
  orders,
}: {
  orders: LiveOrder[];
}) {
  const active = orders.filter(
    (o) => o.status === "pending" || o.status === "preparing" || o.status === "ready"
  );
  const doneToday = orders.filter((o) => o.status === "completed");

  return (
    <div className="grid gap-6" style={{ perspective: 1200 }}>
      <div className="grid grid-cols-3 gap-4">
        {COLUMNS.map((col, ci) => {
          const list = active
            .filter((o) => o.status === col.status)
            .sort((a, b) => b.created_at.localeCompare(a.created_at));
          return (
            <section
              key={col.status}
              className="rounded-xl border border-zinc-200/70 bg-zinc-50/60 p-3"
            >
              <header className="mb-3 flex items-center gap-2 px-1">
                <span
                  className="h-2.5 w-2.5 rounded-full"
                  style={{ backgroundColor: col.accent }}
                />
                <h2 className="text-sm font-semibold text-zinc-700">{col.title}</h2>
                <motion.span
                  key={list.length}
                  initial={{ scale: 1.4 }}
                  animate={{ scale: 1 }}
                  transition={SPRING}
                  className="ml-auto rounded-full bg-zinc-200/70 px-2 py-0.5 text-xs font-bold text-zinc-600 tabular-nums"
                >
                  {list.length}
                </motion.span>
              </header>
              <motion.div layout className="flex flex-col gap-3">
                <AnimatePresence mode="popLayout">
                  {list.map((o) => (
                    <OrderCard key={o.id} order={o} />
                  ))}
                </AnimatePresence>
                {list.length === 0 && (
                  <motion.p
                    initial={{ opacity: 0 }}
                    animate={{ opacity: 1 }}
                    className="py-6 text-center text-sm italic text-zinc-400"
                  >
                    {ci === 0 ? "Waiting for first order…" : "—"}
                  </motion.p>
                )}
              </motion.div>
            </section>
          );
        })}
      </div>

      {/* completed strip */}
      <section className="rounded-xl border border-zinc-200/70 bg-white p-4">
        <h2 className="mb-2 text-sm font-semibold text-zinc-700">
          Completed today · {doneToday.length}
        </h2>
        <div className="flex flex-wrap gap-2">
          {doneToday
            .slice()
            .reverse()
            .map((o) => (
              <span
                key={o.id}
                className="rounded-full border border-zinc-200 bg-zinc-50 px-3 py-1.5 font-mono text-xs text-zinc-500"
              >
                #{o.id.slice(0, 8)} · ${o.total.toFixed(2)}
              </span>
            ))}
          {doneToday.length === 0 && (
            <span className="text-sm italic text-zinc-400">Nothing closed yet.</span>
          )}
        </div>
      </section>
    </div>
  );
}
