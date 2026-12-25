// MESA motion system — shared tokens (see docs "Mesa Motion" spec)
import type { Transition } from "framer-motion";

export const SPRING: Transition = { type: "spring", stiffness: 260, damping: 24 };

export const depthIn = {
  initial: { opacity: 0, x: 0, y: 16, z: -40, rotateX: 6 },
  animate: { opacity: 1, x: 0, y: 0, z: 0, rotateX: 0 },
  exit: { opacity: 0, x: -32, z: -20, transition: { duration: 0.3 } },
};

export const slideIn = {
  initial: { opacity: 0, y: 12 },
  animate: { opacity: 1, y: 0 },
  exit: { opacity: 0, y: -12 },
};
