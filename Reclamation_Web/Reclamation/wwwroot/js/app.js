const jeton = document.querySelector('[name=__RequestVerificationToken]').value;
let vus = null;
async function post(url, body) {
  const r = await fetch(url, { method: 'POST', body, headers: { RequestVerificationToken: jeton } });
  if (!r.ok) alert(r.status < 500 ? await r.text() : 'Erreur serveur ou GLPI');
  await charger(); return r.ok;
}
f.onsubmit = async e => { e.preventDefault(); const b = e.submitter; b.disabled = true; if (await post('/Home/Envoyer', new FormData(f))) f.message.value = ''; b.disabled = false; };
function texte(d) {
  if (d.statut === 'Pris') return 'Prise en main par ' + d.technicien;
  if (d.statut === 'Resolu') return `Résolue par ${d.technicien} en ${d.duree}\nSolution : ${d.solution ?? ''}`;
  return 'En attente';
}
async function charger() {
  const data = await (await fetch('/Home/Liste')).json();
  const cles = new Set(data.map(d => d.id + d.statut));
  if (vus && Notification.permission === 'granted')
    data.filter(d => !vus.has(d.id + d.statut)).forEach(d => new Notification(d.type + ' (GLPI #' + d.glpiId + ')', { body: d.expediteur + ' : ' + texte(d) }));
  if (vus) data.filter(d => !vus.has(d.id + d.statut)).forEach(d => popup('🔔 ' + d.type + ' : ' + d.expediteur, d.message + '\n' + texte(d)));
  if (vus && data.some(d => !vus.has(d.id + d.statut))) window.chrome?.webview?.postMessage('nouveau');
  vus = cles;
  l.replaceChildren(...data.map(d => {
    const n = document.createElement('div'); n.className = 'n ' + d.statut;
    n.textContent = `${d.type} · GLPI #${d.glpiId} · ${d.expediteur}\n${d.message}\n${texte(d)}\n`;
    const bouton = (label, a) => { const b = document.createElement('button'); b.textContent = label;
      b.onclick = () => { const x = new FormData();
        if (a === 'resoudre') { const s = prompt('Qu’avez-vous fait pour que ça marche ?'); if (!s?.trim()) return; x.append('solution', s); }
        b.disabled = true; x.append('id', d.id); x.append('action2', a); post('/Home/Agir', x); }; n.append(b); };
    if (d.tech && d.statut === 'Nouveau') bouton('Prendre', 'prendre');
    if (d.tech && d.statut === 'Pris') bouton('Résolu', 'resoudre');
    if (d.mien && d.statut === 'Resolu') bouton('Clôturer', 'cloturer');
    return n;
  }));
}
charger(); setInterval(charger, 5000);

// Pop-up en bas à droite, avec un bip
function popup(titre, message) {
  let zone = document.getElementById('popups');
  if (!zone) { zone = document.createElement('div'); zone.id = 'popups'; document.body.append(zone); }
  const p = document.createElement('div'); p.className = 'popup'; p.textContent = titre + '\n' + message;
  p.title = 'Cliquer pour fermer'; p.onclick = () => p.remove();
  zone.append(p);
  try {
    const a = new AudioContext(), o = a.createOscillator();
    o.connect(a.destination); o.start(); o.stop(a.currentTime + 0.2);
  } catch { }
}
