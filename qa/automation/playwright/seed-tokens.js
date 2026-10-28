process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0';
const fs = require('fs');
const path = require('path');

const ACCOUNTS = {
  admin:    { email: 'qa.admin@etms.local',       pwd: 'Qa!Admin2026' },
  director: { email: 'qa.director@etms.local',    pwd: 'Qa!Director2026' },
  mgrIt:    { email: 'qa.manager.it@etms.local',  pwd: 'Qa!Manager2026' },
  mgrHr:    { email: 'qa.manager.hr@etms.local',  pwd: 'Qa!Manager2026' },
  empIt:    { email: 'qa.employee.it@etms.local', pwd: 'Qa!Employee2026' },
  empHr:    { email: 'qa.employee.hr@etms.local', pwd: 'Qa!Employee2026' },
  watcher:  { email: 'qa.watcher@etms.local',     pwd: 'Qa!Watcher2026' }
};

function isTokenValid(token) {
  if (!token) return false;
  try {
    const parts = token.split('.');
    if (parts.length !== 3) return false;
    const payload = JSON.parse(Buffer.from(parts[1], 'base64').toString('utf-8'));
    if (payload.exp && Date.now() / 1000 > payload.exp - 60) {
      return false;
    }
    return true;
  } catch {
    return false;
  }
}

(async () => {
  const cachePath = path.resolve(__dirname, '.token-cache.json');
  let cache = {};
  if (fs.existsSync(cachePath)) {
    try { cache = JSON.parse(fs.readFileSync(cachePath, 'utf8')); } catch {}
  }
  for (const [k, v] of Object.entries(ACCOUNTS)) {
    const key = `${v.email}:${v.pwd}`;
    if (cache[key] && isTokenValid(cache[key].accessToken)) {
      console.log('Already cached & valid:', k);
      continue;
    }
    try {
      const res = await fetch('https://localhost:7154/api/auth/login', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ email: v.email, password: v.pwd })
      });
      if (res.ok) {
        cache[key] = await res.json();
        console.log('Cached:', k, v.email);
      } else {
        console.log('Failed:', k, res.status);
      }
      await new Promise(r => setTimeout(r, 600));
    } catch (e) {
      console.log('Error:', k, e.message);
    }
  }
  fs.writeFileSync(cachePath, JSON.stringify(cache, null, 2));
  console.log('Saved .token-cache.json with', Object.keys(cache).length, 'entries');
})();
