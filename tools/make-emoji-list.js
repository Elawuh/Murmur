const fs=require('fs');const [,,cat,msgr,mine,dir,out]=process.argv;
const c=JSON.parse(fs.readFileSync(cat,'utf8'));
const known=new Set(fs.readFileSync(msgr,'utf8').split(/\r?\n/).filter(Boolean));
const files=new Set(fs.readdirSync(dir).map(f=>f.replace('.png','')));
const bare=f=>f.split('-').filter(x=>x!=='fe0f').join('-');
const extra={};
for(const l of fs.readFileSync(mine,'utf8').split('\n')) if(l[0]!=='#') for(const p of l.trim().split(' ')){if(!p)continue;const i=p.indexOf('=');const k=bare([...p.slice(i+1)].map(ch=>ch.codePointAt(0).toString(16)).join('-'));(extra[k]??=[]).push(...p.slice(0,i).split(','));}
const byFile=new Map(c.emoji.map(e=>[bare(e.file),e]));
for(const k in extra) if(!byFile.has(k)) console.log('not in set',k,extra[k]);
// a name must mean one emoji: the catalogue's own names win over extra ones
const owner=new Map();
for(const e of c.emoji) for(const s of e.short) if(!owner.has(s)) owner.set(s,e.file);
for(const e of c.emoji) for(const s of extra[bare(e.file)]||[]) if(!owner.has(s)) owner.set(s,e.file);
let o='',g=-1,missing=0,pref=0;const all=new Set();
for(const e of c.emoji){
  let names=[...new Set([...(extra[bare(e.file)]||[]),...e.short])].filter(s=>owner.get(s)===e.file&&/^[a-z0-9_+-]{2,40}$|^[a-z]$/.test(s));
  if(!names.length){console.log('no name',e.label,e.short);continue;}
  const k=names.find(n=>known.has(n)); if(k){pref++;names=[k,...names.filter(n=>n!==k)];}
  if(!files.has(e.file)){missing++;continue;}
  names.forEach(n=>all.add(n));
  if(e.group!==g){g=e.group;o+='# '+c.groups[g]+'\n';}
  const tones=(e.tones||[]).map(t=>typeof t==='string'?t:t.file).filter(t=>files.has(t));
  o+=[names.join(','),e.file,(e.tags||''),tones.join(' ')].join('|')+'\n';
}
fs.writeFileSync(out,o);
console.log('emoji',c.emoji.length,'missing file',missing,'preferred known to messenger',pref);
const miss=[...known].filter(n=>!all.has(n));console.log('messenger names not covered',miss.length,miss.slice(0,60).join(' '));
console.log('longest',Math.max(...[...all].map(n=>n.length)));
