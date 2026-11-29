// Script of the HTML manual (loaded from <head> as an external file because the app's Content-Security-Policy forbids inline scripts).
// 1. Theme: reads the app's stored choice before first paint (same key and old values as frontend/src/context/themeState.ts),
//    falls back to the operating system, sets data-theme on <html>. The manual is served from the app's origin, so the storage is shared.
// 2. Contents: marks the entry of the heading that is currently being read.
(function () {
  var root = document.documentElement
  var theme = null
  try {
    var v = localStorage.getItem('klarix_theme') || localStorage.getItem('fluxo_theme')
    if (v === 'light' || v === 'light-color') theme = 'light'
    else if (v === 'dark' || v === 'dark-color' || v === 'color') theme = 'dark'
  } catch (e) { /* storage refused: use the system value */ }
  if (!theme) {
    try { theme = window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light' } catch (e) { theme = 'light' }
  }
  root.setAttribute('data-theme', theme)

  function start() {
    var nav = document.querySelector('nav.toc')
    if (!nav || !('IntersectionObserver' in window)) return
    var links = {}
    var heads = []
    nav.querySelectorAll('a[href^="#"]').forEach(function (a) {
      var id = decodeURIComponent(a.getAttribute('href').slice(1))
      var h = document.getElementById(id)
      if (h) { links[id] = a; heads.push(h) }
    })
    if (!heads.length) return
    var reduce = window.matchMedia('(prefers-reduced-motion: reduce)')
    var topOffset = function () { return parseFloat(getComputedStyle(root).fontSize) * 5.5 }
    var currentId = null
    function setCurrent(id) {
      if (id === currentId) return
      currentId = id
      nav.querySelectorAll('.current, .parent').forEach(function (n) { n.classList.remove('current', 'parent'); n.removeAttribute('aria-current') })
      var a = links[id]
      if (!a) return
      a.classList.add('current')
      a.setAttribute('aria-current', 'location')
      var li = a.parentElement
      if (li && li.classList.contains('l2')) {
        var p = li.previousElementSibling
        while (p && !p.classList.contains('l1')) p = p.previousElementSibling
        if (p) p.firstElementChild.classList.add('parent')
      }
      // keep the entry visible inside the contents' own scroll area, without moving the page
      var ar = a.getBoundingClientRect(), nr = nav.getBoundingClientRect()
      if (ar.top < nr.top + 8 || ar.bottom > nr.bottom - 8) {
        nav.scrollTo({ top: nav.scrollTop + (ar.top - nr.top) - nr.height / 3, behavior: reduce.matches ? 'auto' : 'smooth' })
      }
    }
    // the current heading is the last one whose top has passed the sticky bar
    function update() {
      var cur = heads[0]
      for (var i = 0; i < heads.length; i++) {
        if (heads[i].getBoundingClientRect().top - topOffset() <= 1) cur = heads[i]; else break
      }
      setCurrent(cur.id)
    }
    var io = new IntersectionObserver(update, { rootMargin: '-' + Math.round(topOffset()) + 'px 0px 0px 0px', threshold: [0, 1] })
    heads.forEach(function (h) { io.observe(h) })
    window.addEventListener('hashchange', update)
    update()
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', start); else start()
})()
