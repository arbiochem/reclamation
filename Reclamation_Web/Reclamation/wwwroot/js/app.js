const jeton = document.querySelector('[name=__RequestVerificationToken]').value;
let vus = null;
async function post(url, body) {
  const r = await fetch(url, { method: 'POST', body, headers: { RequestVerificationToken: jeton } });
  if (!r.ok) alert('Erreur ' + r.status + ' : ' + (await r.text() || '(sans message)'));
  await charger(); return r.ok;
}
f.onsubmit = async e => { e.preventDefault(); const b = e.submitter; b.disabled = true; if (await post('/Home/Envoyer', new FormData(f))) f.reset(); b.disabled = false; };
function texte(d) {
  if (d.statut === 'Pris') return 'Prise en main par ' + d.technicien;
  if (d.statut === 'Resolu') return `Résolue par ${d.technicien} en ${d.duree}\nSolution : ${d.solution ?? ''}`;
  if (d.statut === 'Attente') return `En attente (${d.technicien})\nJustification : ${d.justification}`;
  return 'Nouvelle';
}
async function charger() {
  const data = (await (await fetch('/Home/Liste')).json()).filter(d => d.statut !== 'Resolu' || d.mien);
  const cles = new Set(data.map(d => d.id + d.statut));
  if (vus && Notification.permission === 'granted')
    data.filter(d => !vus.has(d.id + d.statut)).forEach(d => new Notification(d.type + ' (GLPI #' + d.glpiId + ')', { body: d.expediteur + ' : ' + texte(d) }));
  if (vus) data.filter(d => !vus.has(d.id + d.statut)).forEach(d => popup('🔔 ' + d.type + ' : ' + d.expediteur, d.message + '\n' + texte(d)));
  if (vus && data.some(d => !vus.has(d.id + d.statut))) window.chrome?.webview?.postMessage('nouveau');
  vus = cles;
  const occupe = data.some(d => (d.statut === 'Nouveau' || d.statut === 'Pris') && (d.mien || d.tech));
  const petit = f.previousElementSibling;
  [f, petit, petit.previousElementSibling].forEach(e => e.style.display = occupe ? 'none' : '');
  l.replaceChildren(...data.map(d => {
    const n = document.createElement('div'); n.className = 'n ' + d.statut;
    n.textContent = `${d.type} · GLPI #${d.glpiId} · ${d.expediteur}\n${d.message}\n${texte(d)}\n`;
    const bouton = (label, a) => { const b = document.createElement('button'); b.textContent = label;
      b.onclick = () => { const x = new FormData();
        if (a === 'resoudre') { x.append('id', d.id); x.append('action2', a); resoudre(x); return; }
        if (a === 'attendre') { const m = prompt('Justification de la mise en attente :'); if (!m?.trim()) return; x.append('solution', m); }
        b.disabled = true; x.append('id', d.id); x.append('action2', a); post('/Home/Agir', x); }; n.append(b); };
    if (d.tech && d.statut === 'Nouveau') bouton('Prendre', 'prendre');
    if (d.tech && d.statut === 'Pris') { bouton('Résolu', 'resoudre'); bouton('En attente', 'attendre'); }
    if (d.tech && d.statut === 'Attente') bouton('Reprendre', 'reprendre');
    if (d.mien && d.statut === 'Resolu') bouton('Clôturer', 'cloturer');
    return n;
  }));
}
charger(); setInterval(charger, 5000);

// Pop-up en bas à droite, avec un bip
function popup(titre, message) {
  let zone = document.getElementById('popups');
  if (!zone) { zone = document.createElement('div'); zone.id = 'popups'; document.body.append(zone); }
  const p = document.createElement('div');
  p.className = 'popup';
  p.textContent = titre + '\n' + message;
  p.onclick = () => p.remove();
  zone.replaceChildren(p);              // une seule notification à la fois
  setTimeout(() => p.remove(), 8000);
}

// Observateurs : recherche avec suggestions, comme dans GLPI
(() => {
  const select = f.querySelector('[name=observateurs]');
  if (!select) return;
  const sans = s => s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
  const creer = (tag, classe) => Object.assign(document.createElement(tag), { className: classe });
  const zone = creer('div', 'tags'), puces = creer('div', 'puces'), liste = creer('div', 'suggestions');
  const saisie = Object.assign(document.createElement('input'), { placeholder: 'Rechercher un observateur…', autocomplete: 'off' });
  zone.append(puces, saisie, liste);
  select.hidden = true;
  select.after(zone);
  if (select.previousElementSibling?.tagName === 'LABEL') select.previousElementSibling.textContent = 'Observateurs (facultatif)';

  function afficherPuces() {
    puces.replaceChildren(...[...select.selectedOptions].map(o => {
      const b = Object.assign(creer('button', 'puce'), { type: 'button', textContent: '× ' + o.text });
      b.onclick = () => { o.selected = false; afficherPuces(); };
      return b;
    }));
  }
  function choisir(o) { o.selected = true; saisie.value = ''; liste.replaceChildren(); afficherPuces(); saisie.focus(); }
  function chercher() {
    const mots = sans(saisie.value).split(' ').filter(Boolean);
    const trouves = [...select.options].filter(o => !o.selected && mots.every(m => sans(o.text).includes(m))).slice(0, 50);
    liste.replaceChildren(...trouves.map(o => {
      const d = creer('div', ''); d.textContent = o.text;
      d.onmousedown = e => { e.preventDefault(); choisir(o); };
      return d;
    }));
  }
  saisie.oninput = saisie.onfocus = chercher;
  saisie.onblur = () => liste.replaceChildren();
  saisie.onkeydown = e => {
    if (e.key === 'Enter') { e.preventDefault(); liste.firstChild?.onmousedown(e); }
    if (e.key === 'Escape') liste.replaceChildren();
  };
  f.addEventListener('reset', () => setTimeout(afficherPuces));
})();

// Fenêtre « Résolu » : travail effectué et lieu de résolution
function resoudre(donnees) {
  const d = document.createElement('dialog');
  const texte = Object.assign(document.createElement('textarea'), { placeholder: 'Qu’avez-vous fait pour que ça marche ?' });
  const lieu = f.querySelector('[name=lieu]').cloneNode(true);
  lieu.value = '0';
  const ok = Object.assign(document.createElement('button'), { textContent: 'Valider' });
  const non = Object.assign(document.createElement('button'), { textContent: 'Annuler' });
  ok.onclick = () => {
    if (!texte.value.trim()) return texte.focus();
    donnees.append('solution', texte.value);
    donnees.append('lieu', lieu.value);
    d.close();
    post('/Home/Agir', donnees);
  };
  non.onclick = () => d.close();
  d.onclose = () => d.remove();
  d.append(texte, lieu, ok, non);
  document.body.append(d);
  d.showModal();
}
