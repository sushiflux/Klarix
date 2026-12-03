import { useEffect } from 'react'

// Registry of unsaved input in this window (an open form, a half-written entry). The restart for a program update asks it before it
// closes the program: nothing registered -> restart at once, else the restart dialog names what would be lost. It lives outside React
// so any form can register without a provider; the dialog reads it once when it opens.

interface Entry { id: number; label: string }

const entries = new Map<number, Entry>()
let nextId = 1

/** Registers one piece of unsaved input; returns the function that removes it again. */
export function registerRunningWork(label: string): () => void {
  const id = nextId++
  entries.set(id, { id, label })
  return () => { entries.delete(id) }
}

/** The labels of everything registered right now, in the order of registration, without duplicates. */
export function getRunningWork(): string[] {
  return [...new Set([...entries.values()].map((e) => e.label))]
}

/** Test helper. */
export function resetRunningWork(): void {
  entries.clear()
}

/** A component holds unsaved input as long as `active` is true (and the label is the text shown in the restart dialog). */
export function useRunningWork(active: boolean, label: string): void {
  useEffect(() => (active ? registerRunningWork(label) : undefined), [active, label])
}
