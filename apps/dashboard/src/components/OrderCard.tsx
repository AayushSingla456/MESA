"use client";

import { motion } from "framer-motion";
import { depthIn, SPRING } from "@/lib/motion";
import StatusChip from "./StatusChip";
import type { Order, OrderItem } from "mesa-shared";

type LiveOrder = Order & { items?: OrderItem[] };

export default function OrderCard({ order }: { order: LiveOrder }) {
  const items = order.items ?? [];
  return (
    <motion.article
      layout
      {...depthIn}
      transition={SPRING}
      style={{ transformStyle: "preserve-3d" }}
      className="rounded-xl border border-zinc-200/70 bg-white p-4 shadow-sm"
    >
      <div className="flex items-center justify-between gap-2">
        <span className="font-mono text-xs text-zinc-400">
          #{order.id.slice(0, 8)}
        </span>
        <StatusChip status={order.status} live />
      </div>

      <p className="mt-2 text-sm text-zinc-700">
        {items.length > 0 ? (
          <>
            {items.slice(0, 3).map((i) => (
              <span key={i.id} className="mr-1.5 inline-block">
                {i.qty}× {i.item_name}
              </span>
            ))}
            {items.length > 3 && (
              <span className="text-zinc-400">+{items.length - 3} more</span>
            )}
          </>
        ) : (
          <span className="italic text-zinc-400">no items</span>
        )}
      </p>

      <div className="mt-3 flex items-center justify-between border-t border-dashed border-zinc-100 pt-3">
        <span className="text-xs text-zinc-400">
          {order.source === "mobile" ? "📱 mobile" : "🖥️ pos"}
          {order.notes ? ` · “${order.notes}”` : ""}
        </span>
        <span className="text-base font-bold text-zinc-900 tabular-nums">
          ${order.total.toFixed(2)}
        </span>
      </div>
    </motion.article>
  );
}
