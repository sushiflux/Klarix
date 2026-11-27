import api from './client'

export interface Category {
  id: number
  userId: number
  name: string
  color: string
  icon: string
  isDefault: boolean
  parentCategoryId: number | null
}

export type CategoryInput = Omit<Category, 'id' | 'userId'>

export const getAll = () =>
  api.get<Category[]>('/categories').then((r) => r.data)

export const create = (cat: CategoryInput) =>
  api.post<Category>('/categories', cat).then((r) => r.data)

export const update = (id: number, cat: CategoryInput) =>
  api.put<Category>(`/categories/${id}`, cat).then((r) => r.data)

export const remove = (id: number) =>
  api.delete(`/categories/${id}`)

export interface CategoryWithChildren extends Category {
  children: Category[]
}

// Baut aus der flachen Kategorienliste eine Eltern->Kinder-Gruppierung — wird von
// CategorySelect, Categories.tsx und Budget.tsx gemeinsam genutzt, damit die Gruppierungslogik
// nicht mehrfach dupliziert wird.
export function groupByParent(cats: Category[]): CategoryWithChildren[] {
  const parents = cats.filter(c => !c.parentCategoryId)
  return parents.map(p => ({ ...p, children: cats.filter(c => c.parentCategoryId === p.id) }))
}
