import { useEffect, useState } from 'react'
import { useTranslation } from 'react-i18next'
import * as catApi from '../api/categories'
import * as pmApi from '../api/paymentMethods'
import * as lendersApi from '../api/lenders'
import type { PaymentMethod } from '../api/paymentMethods'
import type { Lender } from '../api/lenders'
import { useAuth } from '../context/AuthContext'
import { useConfirm, useInform } from '../components/dialogs/useConfirm'
import { useScreenHints } from '../components/helper/useScreenHints'
import type { ScreenHints } from '../components/helper/types'
import Segmented from '../components/controls/Segmented'
import ErrorNotice from '../components/feedback/ErrorNotice'
import Modal from '../components/shared/Modal'
import CategoryIcon from '../components/shared/CategoryIcon'
import CategoryForm from './categories/CategoryForm'
import { ParentList, SubPanel } from './categories/CategoryLists'
import EntryGrid from './categories/EntryGrid'
import LenderForm from './categories/LenderForm'
import PaymentMethodForm from './categories/PaymentMethodForm'
import PmIcon from './categories/PmIcon'
import { useUrlParams } from '../hooks/useUrlParams'

type Cat = catApi.Category

const TABS = ['categories', 'payment-methods', 'lenders'] as const
type Tab = (typeof TABS)[number]

// Everything that defines the view lives in the URL, so F5 keeps the tab, the selected main category and the open dialog.
//   tab: active list, parent: selected main category, dialog: 'new' | 'edit', id: entry being edited, sub: parent of a new subcategory
const URL_DEFAULTS = { tab: 'categories', parent: '', dialog: '', id: '', sub: '' }

const SCREEN_HINTS: ScreenHints = {
  screen: 'categories',
  steps: [
    { id: 'tabs', target: 'categories-tabs', titleKey: 'categories:hints.tabs.title', bodyKey: 'categories:hints.tabs.body' },
    { id: 'parents', target: 'categories-parents', titleKey: 'categories:hints.parents.title', bodyKey: 'categories:hints.parents.body' },
    { id: 'addParent', target: 'categories-add-parent', titleKey: 'categories:hints.addParent.title', bodyKey: 'categories:hints.addParent.body' },
    { id: 'subs', target: 'categories-subs', titleKey: 'categories:hints.subs.title', bodyKey: 'categories:hints.subs.body' },
    { id: 'addSub', target: 'categories-add-sub', titleKey: 'categories:hints.addSub.title', bodyKey: 'categories:hints.addSub.body' },
  ],
}

const toId = (s: string): number | null => (/^\d+$/.test(s) ? parseInt(s, 10) : null)

export default function Categories() {
  const { t } = useTranslation('categories')
  const { user } = useAuth()
  const confirm = useConfirm()
  const inform = useInform()
  useScreenHints(SCREEN_HINTS)

  const [url, setUrl] = useUrlParams(URL_DEFAULTS)
  const tab: Tab = (TABS as readonly string[]).includes(url.tab) ? (url.tab as Tab) : 'categories'

  const [categories, setCategories] = useState<Cat[]>([])
  const [paymentMethods, setPaymentMethods] = useState<PaymentMethod[]>([])
  const [lenders, setLenders] = useState<Lender[]>([])
  const [loading, setLoading] = useState(true)
  const [loadError, setLoadError] = useState<unknown>(null)
  const [reloadKey, setReloadKey] = useState(0)

  useEffect(() => {
    let alive = true
    Promise.all([catApi.getAll(), pmApi.getAll(), lendersApi.getAll()])
      .then(([c, p, l]) => {
        if (!alive) return
        setCategories(c)
        setPaymentMethods(p)
        setLenders(l)
        setLoadError(null)
      })
      .catch((err) => { if (alive) setLoadError(err) })
      .finally(() => { if (alive) setLoading(false) })
    return () => { alive = false }
  }, [reloadKey])

  const retry = () => { setLoading(true); setReloadKey((k) => k + 1) }
  const refreshCategories = async () => setCategories(await catApi.getAll())
  const refreshPaymentMethods = async () => setPaymentMethods(await pmApi.getAll())
  const refreshLenders = async () => setLenders(await lendersApi.getAll())

  // The server only lets the owner change a category and never a default one. Same rule here, so no button leads to a refusal.
  const isLocked = (c: Cat) => c.isDefault || (!!user && c.userId !== user.userId)
  const canAddTo = (c: Cat) => !user || c.userId === user.userId

  const grouped = catApi.groupByParent(categories)
  const selected = grouped.find((p) => p.id === toId(url.parent))

  const editId = toId(url.id)
  const dialogOpen = url.dialog === 'new' || (url.dialog === 'edit' && editId !== null)
  const closeDialog = () => setUrl({ dialog: '', id: '', sub: '' })
  const openNew = (sub = '') => setUrl({ dialog: 'new', id: '', sub })
  const openEdit = (id: number) => setUrl({ dialog: 'edit', id: String(id), sub: '' })

  const setTab = (next: Tab) => setUrl({ tab: next, dialog: '', id: '', sub: '' })

  // ── Categories ──────────────────────────────────────────────

  const saveCategory = async (data: catApi.CategoryInput) => {
    if (url.dialog === 'new') {
      const created = await catApi.create(data)
      // A new main category is selected right away, so the user can add its first subcategory without searching for it.
      if (!data.parentCategoryId) setUrl({ parent: String(created.id) })
    } else if (editId !== null) {
      await catApi.update(editId, data)
    }
    await refreshCategories()
  }

  const deleteCategory = async (cat: Cat) => {
    const children = categories.filter((c) => c.parentCategoryId === cat.id)
    if (children.length > 0) {
      await inform({
        title: t('delete.hasChildrenTitle', { name: cat.name }),
        message: t('delete.hasChildrenMessage', { name: cat.name, count: children.length }),
        tone: 'info',
      })
      return
    }
    const isParent = !cat.parentCategoryId
    const ok = await confirm({
      title: t('delete.categoryTitle', { name: cat.name }),
      message: t(isParent ? 'delete.categoryParentMessage' : 'delete.categorySubMessage', { name: cat.name }),
      confirmLabel: t('delete.confirm'),
      tone: 'danger',
    })
    if (!ok) return
    try {
      await catApi.remove(cat.id)
      // A deleted selection must not stay in the address, or the right panel would point at nothing.
      if (toId(url.parent) === cat.id) setUrl({ parent: '' })
      await refreshCategories()
    } catch (err) {
      await inform({ title: t('errors.deleteCategory', { name: cat.name }), error: err, tone: 'error' })
    }
  }

  // ── Payment methods and lenders ─────────────────────────────

  const savePm = async (name: string, icon: string, color: string) => {
    if (url.dialog === 'new') await pmApi.create(name, icon, color)
    else if (editId !== null) await pmApi.update(editId, name, icon, color)
    await refreshPaymentMethods()
  }

  const deletePm = async (pm: PaymentMethod) => {
    const ok = await confirm({
      title: t('delete.pmTitle', { name: pm.name }),
      message: t('delete.pmMessage', { name: pm.name }),
      confirmLabel: t('delete.confirm'),
      tone: 'danger',
    })
    if (!ok) return
    try {
      await pmApi.remove(pm.id)
      await refreshPaymentMethods()
    } catch (err) {
      await inform({ title: t('errors.deletePm', { name: pm.name }), error: err, tone: 'error' })
    }
  }

  const saveLender = async (name: string, icon: string, color: string) => {
    if (url.dialog === 'new') await lendersApi.create(name, icon, color)
    else if (editId !== null) await lendersApi.update(editId, name, icon, color)
    await refreshLenders()
  }

  const deleteLender = async (lender: Lender) => {
    const ok = await confirm({
      title: t('delete.lenderTitle', { name: lender.name }),
      message: t('delete.lenderMessage', { name: lender.name }),
      confirmLabel: t('delete.confirm'),
      tone: 'danger',
    })
    if (!ok) return
    try {
      await lendersApi.remove(lender.id)
      await refreshLenders()
    } catch (err) {
      await inform({ title: t('errors.deleteLender', { name: lender.name }), error: err, tone: 'error' })
    }
  }

  // ── Dialog (which entry, found by the id in the URL) ────────

  const editedCategory = editId !== null ? categories.find((c) => c.id === editId) : undefined
  const editedPm = editId !== null ? paymentMethods.find((p) => p.id === editId) : undefined
  const editedLender = editId !== null ? lenders.find((l) => l.id === editId) : undefined
  const newSubParent = url.dialog === 'new' ? toId(url.sub) : null

  const renderDialog = () => {
    if (loading || !dialogOpen) return null
    const isNew = url.dialog === 'new'
    if (tab === 'categories' && (isNew || editedCategory)) {
      // key: another entry or a reopened dialog starts with fresh form state
      return (
        <Modal key={`cat-${url.dialog}-${url.id}-${url.sub}`} title={isNew ? t(newSubParent ? 'dialog.newSub' : 'dialog.newCategory') : t('dialog.editCategory')} onClose={closeDialog}>
          <CategoryForm cat={isNew ? undefined : editedCategory} categories={categories} defaultParentId={newSubParent} onSave={saveCategory} onClose={closeDialog} />
        </Modal>
      )
    }
    if (tab === 'payment-methods' && (isNew || editedPm)) {
      return (
        <Modal key={`pm-${url.dialog}-${url.id}`} title={t(isNew ? 'dialog.newPm' : 'dialog.editPm')} onClose={closeDialog}>
          <PaymentMethodForm pm={isNew ? undefined : editedPm} usedColors={paymentMethods.map((p) => p.color)} onSave={savePm} onClose={closeDialog} />
        </Modal>
      )
    }
    if (tab === 'lenders' && (isNew || editedLender)) {
      return (
        <Modal key={`lender-${url.dialog}-${url.id}`} title={t(isNew ? 'dialog.newLender' : 'dialog.editLender')} onClose={closeDialog}>
          <LenderForm lender={isNew ? undefined : editedLender} usedColors={lenders.map((l) => l.color)} onSave={saveLender} onClose={closeDialog} />
        </Modal>
      )
    }
    return null
  }

  return (
    <div className="cl-page">
      <div className="cl-page-header">
        <div>
          <h1 className="cl-page-title m-0">{t('title')}</h1>
          <div className="cl-page-sub">{t('subtitle')}</div>
        </div>
      </div>

      <div className="cl-cm-tabs mb-5" data-hint="categories-tabs">
        <Segmented
          ariaLabel={t('tabs.label')}
          value={tab}
          onChange={setTab}
          options={[
            { value: 'categories', label: t('tabs.categories') },
            { value: 'payment-methods', label: t('tabs.paymentMethods') },
            { value: 'lenders', label: t('tabs.lenders') },
          ]}
        />
      </div>

      {loadError != null && (
        <div className="cl-cm-notice mb-5"><ErrorNotice error={loadError} title={t('errors.load')} onRetry={retry} /></div>
      )}

      {loading ? (
        <div className="cl-cm-loading flex min-h-[200px] justify-center p-[3rem_0]"><div className="cl-spinner" role="status" aria-label={t('loading')} /></div>
      ) : (
        <>
          {tab === 'categories' && (
            <div className="cl-cm-manager grid grid-cols-[minmax(0,1fr)_minmax(0,1.4fr)] gap-5 [align-items:start] to-900:grid-cols-[minmax(0,1fr)]">
              <ParentList
                groups={grouped}
                selectedId={selected?.id ?? null}
                isLocked={isLocked}
                onSelect={(id) => setUrl({ parent: String(id) })}
                onAdd={() => openNew()}
                onEdit={(c) => openEdit(c.id)}
                onDelete={deleteCategory}
              />
              <SubPanel
                parent={selected}
                isLocked={isLocked}
                canAddTo={canAddTo}
                onAdd={(parentId) => openNew(String(parentId))}
                onEdit={(c) => openEdit(c.id)}
                onDelete={deleteCategory}
              />
            </div>
          )}

          {tab === 'payment-methods' && (
            <EntryGrid
              items={paymentMethods}
              hint="categories-payment-methods"
              addLabel={t('pm.add')}
              editLabel={(name) => t('pm.edit', { name })}
              deleteLabel={(name) => t('pm.delete', { name })}
              renderIcon={(pm) => <PmIcon icon={pm.icon} size={22} color={pm.color} />}
              onAdd={() => openNew()}
              onEdit={(pm) => openEdit(pm.id)}
              onDelete={deletePm}
            />
          )}

          {tab === 'lenders' && (
            <EntryGrid
              items={lenders}
              hint="categories-lenders"
              addLabel={t('lender.add')}
              editLabel={(name) => t('lender.edit', { name })}
              deleteLabel={(name) => t('lender.delete', { name })}
              renderIcon={(l) => <CategoryIcon icon={l.icon} name={l.name} size={22} color={l.color} />}
              onAdd={() => openNew()}
              onEdit={(l) => openEdit(l.id)}
              onDelete={deleteLender}
            />
          )}
        </>
      )}

      {renderDialog()}
    </div>
  )
}
