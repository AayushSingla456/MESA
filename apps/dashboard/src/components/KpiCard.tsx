"use client";

import { motion, useInView } from "framer-motion";
import { useRef } from "react";
import Tilt from "./Tilt";

export default function KpiCard({
  label,
  value,
  sub,
  icon,
}: {
  label: string;
  value: string;
  sub?: string;
  icon: string;
}) {
  const ref = useRef(null);
  const inView = useInView(ref, { once: true, margin: "-40px" });

  return (
    <Tilt className="w-full">
      <motion.div
        ref={ref}
        initial={{ opacity: 0, y: 24, scale: 0.96 }}
        animate={inView ? { opacity: 1, y: 0, scale: 1 } : {}}
        transition={{ type: "spring", stiffness: 260, damping: 24 }}
        className="rounded-xl border border-zinc-200/70 bg-white p-5 shadow-[0_1px_2px_rgba(0,0,0,0.04),0_8px_24px_-12px_rgba(245,158,11,0.25)]"
      >
        <div className="flex items-start justify-between">
          <div>
            <p className="text-sm font-medium text-zinc-500">{label}</p>
            <p className="mt-1 text-3xl font-bold tracking-tight text-zinc-900 tabular-nums">
              {value}
            </p>
            {sub && <p className="mt-1 text-xs text-zinc-400">{sub}</p>}
          </div>
          <div
            className="flex h-10 w-10 items-center justify-center rounded-xl text-lg"
            style={{ background: "linear-gradient(135deg,#F59E0B14,#EA580C14)" }}
          >
            {icon}
          </div>
        </div>
      </motion.div>
    </Tilt>
  );
}
