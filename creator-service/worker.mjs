const APP = '1583555585692016694'
const GUILD = '809674432901152779'
const ROLE = '809675050390781952'
const HOME = 'https://vpm.rycia-soulblight.net/creators/'
const BASE = 'https://rycia-creators.ryciasoulblight.workers.dev'
const API = 'https://discord.com/api/v10'
const enc = new TextEncoder()
const fingerprint = /^[a-f0-9]{64}$/
const bytes = s => Uint8Array.from(atob(s), c => c.charCodeAt(0))
const hex = buf => Array.from(new Uint8Array(buf), n => n.toString(16).padStart(2,'0')).join('')
const nonce = () => hex(crypto.getRandomValues(new Uint8Array(32)))
const hash = async data => hex(await crypto.subtle.digest('SHA-256',data))
const now = () => Math.floor(Date.now()/1000)
const esc = s => String(s).replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]))
const cookie = (name,value,age) => '__Host-'+name+'='+value+'; Secure; HttpOnly; SameSite=Lax; Path=/; Max-Age='+age
const read = (r,name) => (r.headers.get('Cookie') || '').split(/;\s*/).find(p=>p.startsWith('__Host-'+name+'='))?.split('=')[1]
function response(body, status=200, extra={}) {
  return new Response(body,{status,headers:{'Content-Type':'text/html;charset=utf-8','Cache-Control':'no-store','Referrer-Policy':'no-referrer',
    'X-Content-Type-Options':'nosniff','X-Frame-Options':'DENY','Content-Security-Policy':"default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'",...extra}})
}
function page(title,body,status=200) {
  return response('<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>'+esc(title)+' · Rycia</title><style>body{background:radial-gradient(ellipse at top,#192b41,#0c0e16 70%);background-attachment:fixed;color:#f4f6ff;font:17px/1.55 system-ui;margin:5vh auto;width:min(670px,91%)}main{border:1px solid #384458;border-radius:20px;padding:clamp(18px,4vw,36px);background:#141925;margin:24px 0}h1{font-size:clamp(28px,5vw,38px);line-height:1.2;margin:0 0 20px;letter-spacing:-.04em}h2{font-size:21px}a,strong{color:#73e7fc}p{color:#c5ccdf}code,textarea{background:#0b101c;color:#deeafe;display:block;width:100%;box-sizing:border-box;border:1px solid #41506a;border-radius:9px;padding:12px;overflow-wrap:anywhere;font-size:15px;user-select:all}button{background:#73e7fc;color:#101425;font-weight:bold;font-size:16px;border:none;border-radius:10px;padding:12px 18px;cursor:pointer}hr{border:0;border-top:1px solid #384458;margin:24px 0}small{color:#abb3c9}summary{cursor:pointer}form{margin:16px 0}label{display:block;margin:14px 0}a{overflow-wrap:anywhere}</style><body><a href="'+HOME+'">← Rycia’s Package Exporter</a><main><h1>'+esc(title)+'</h1>'+body+'</main></body></html>',status)
}
const redirect = (url,token) => response(null,303,{'Location':url,...(token?{'Set-Cookie':token}:{})})
const error = text => page('Couldn’t complete this step','<p>'+esc(text)+'</p><a href="/account">Return to your keys</a>',400)
const login = () => page('Creator sign-in','<p>Use Discord to manage your signing keys. You can register without joining House of the Wolf.</p><a href="/login">Continue with Discord →</a>')
const badge = row => row.endorsed_until > now() ? '<strong>Verified Creator · House of the Wolf</strong><p>Rycia recognizes this account as a creator. Role checked within the past 24 hours. This does not certify package contents.</p>' : '<p>Discord account confirmed. You can use Rycia Signed without the Creator role.</p>'
const link = fp => '<a href="/keys/'+fp+'"><code>'+fp+'</code></a>'
async function discordLogin(req,env,url) {
  const state = read(req,'oauth')
  if (!state || !fingerprint.test(state) || state !== url.searchParams.get('state') || !url.searchParams.get('code')) return error('Sign-in expired or was cancelled. Start again.')
  // Never forward the OAuth secret or bearer token to a redirect target.
  // Manual mode returns redirects as non-OK responses on this Workers runtime.
  const result = await fetch(API+'/oauth2/token',{method:'POST',redirect:'manual',body:new URLSearchParams({
    client_id:APP,client_secret:env.DISCORD_CLIENT_SECRET,code:url.searchParams.get('code'),grant_type:'authorization_code',redirect_uri:BASE+'/callback'
  })})
  if (!result.ok) return error('Discord declined the sign-in. Start again.')
  const {access_token} = await result.json()
  if (!access_token) return error('Discord could not confirm the account.')
  const get = path => fetch(API+path,{redirect:'manual',headers:{Authorization:'Bearer '+access_token}})
  const me = await get('/users/@me')
  if(!me.ok) return error('Discord profile unavailable. Try again later.')
  const {id,username} = await me.json()
  if(!/^\d{17,20}$/.test(id)||typeof username!=='string'||!username.length) return error('Invalid account.')
  const guild = await get('/users/@me/guilds/'+GUILD+'/member')
  const member = guild.ok ? await guild.json() : null
  const until = member?.roles?.includes(ROLE) && !member.pending ? now()+86400 : 0
  const token = nonce(), challenge=nonce(), expiry=now()+900
  const q=(sql,...args)=>env.DB.prepare(sql).bind(...args)
  await env.DB.batch([
    q('DELETE FROM sessions WHERE expiry <= ?',now()),
    q('INSERT INTO sessions (sid,uid,username,challenge,expiry,endorsed_until) VALUES (?,?,?,?,?,?)',await hash(enc.encode(token)),id,username,challenge,expiry,until),
    q('UPDATE creator_keys SET username=?, endorsed_until=? WHERE uid=? AND revoked=0',username,until,id)
  ])
  const r=redirect(BASE+'/account',cookie('session',token,900))
  r.headers.append('Set-Cookie',cookie('oauth','',0))
  return r
}

export async function verifyProof(proof,id,challenge) {
  try {
    const {manifest,modulus,signature} = JSON.parse(proof)
    const n = bytes(modulus), sig=bytes(signature), data=bytes(manifest)
    if(n.length!==384 || n[0]<128 || !(n[383]&1) || sig.length!==384 || data.length>512) return null
    const content=JSON.parse(new TextDecoder('utf-8',{fatal:true}).decode(data))
    if(Object.keys(content).sort().join(',')!=='challenge,createdUtc,discordId,purpose' ||
       content.purpose!=='rycia-vpm-register-v1' || content.discordId!==id || content.challenge!==challenge) return null
    const key=await crypto.subtle.importKey('jwk',{kty:'RSA',n:modulus.replace(/\+/g,'-').replace(/\//g,'_').replace(/=+$/,''),e:'AQAB'},
      {name:'RSASSA-PKCS1-v1_5',hash:'SHA-256'},false,['verify'])
    if(!await crypto.subtle.verify('RSASSA-PKCS1-v1_5',key,sig,data)) return null
    return hash(n)
  } catch { return null }
}

async function handle(req,env) {
  const url=new URL(req.url), path=url.pathname
  if(url.origin!==BASE) return response(null,404)
  const api=path.startsWith('/api/keys/')
  if(req.method==='GET' && (api || path.startsWith('/keys/'))) {
    const fp=path.slice(api ? 10 : 6)
    if (!fingerprint.test(fp)) return response(null,404)
    const row=await env.DB.prepare('SELECT uid,username,revoked,endorsed_until FROM creator_keys WHERE fingerprint=?').bind(fp).first()
    if(api) {
      const status=!row ? 'unregistered' : row.revoked ? 'revoked' : 'linked'
      const record={fingerprint:fp,status}
      if(status==='linked') {
        record.username=row.username
        record.creatorSeconds=Math.max(0,row.endorsed_until-now())
      }
      return response(JSON.stringify(record),200,{'Content-Type':'application/json; charset=utf-8'})
    }
    if(!row) return page('Unregistered signing key','<p>This key has no Discord identity on file.</p><code>'+fp+'</code>',404)
    if(row.revoked) return page('Revoked key','<p>Do not install packages signed with this key. Ask the creator for a new copy.</p><code>'+fp+'</code>')
    return page('Discord-linked signing key','<h2>@'+esc(row.username)+'</h2><p>Discord ID '+esc(row.uid)+'</p>'+badge(row)+'<hr><p>Compare the full SHA-256 fingerprint with the one shown by your importer.</p><code>'+fp+'</code><p>This record confirms who registered the key. It cannot check the file on your computer.</p>')
  }
  if(!env.DISCORD_CLIENT_SECRET) return page('Discord sign-in is being set up','<p>Registration is temporarily unavailable. You can already generate and use a local key in the exporter.</p>',503)
  if(req.method==='GET' && path==='/login') {
    const state=nonce()
    return redirect('https://discord.com/oauth2/authorize?'+new URLSearchParams({client_id:APP,response_type:'code',redirect_uri:BASE+'/callback',scope:'identify guilds.members.read',state}),cookie('oauth',state,300))
  }
  if(req.method==='GET' && path==='/callback') return discordLogin(req,env,url)
  const token=read(req,'session')
  if(!token || !fingerprint.test(token)) return login()
  const sid=await hash(enc.encode(token))
  const user=await env.DB.prepare('SELECT * FROM sessions WHERE sid=? AND expiry>?').bind(sid,now()).first()
  if(!user) return login()
  const csrf=await hash(enc.encode('rycia-form-v1:'+sid))
  const admin=!!env.ADMIN_DISCORD_ID && user.uid===env.ADMIN_DISCORD_ID
  const hidden='<input type="hidden" name="csrf" value="'+csrf+'">'
  if(req.method==='GET' && path==='/admin') {
    if(!admin) return response(null,403)
    const after=url.searchParams.get('after') || ''
    if(after && !fingerprint.test(after)) return error('Invalid page.')
    const {results}=await env.DB.prepare('SELECT fingerprint,uid,username,endorsed_until FROM creator_keys WHERE revoked=0 AND fingerprint>? ORDER BY fingerprint LIMIT 26').bind(after).all()
    const rows=results.slice(0,25).map(row=>'<hr><h2>@'+esc(row.username)+'</h2><p>Discord ID '+esc(row.uid)+'</p>'+link(row.fingerprint)+
      '<details><summary>Revoke this key</summary><form method="post" action="/admin/revoke">'+hidden+
      '<input type="hidden" name="key" value="'+row.fingerprint+'"><label><input type="checkbox" required name="confirm" value="yes"> Permanently block this fingerprint from Rycia Signed exports and installations.</label><button>Revoke permanently</button></form></details>').join('')
    return page('Signing key administration','<a href="/account">My keys</a><p>Active keys in fingerprint order. Check the full fingerprint before revoking a key. This cannot be undone.</p>'+
      (rows||'<p>No active keys on this page.</p>')+(results.length>25?'<hr><a href="/admin?after='+results[24].fingerprint+'">Next page →</a>':''))
  }
  if(req.method==='GET' && path==='/account') {
    const keys=await env.DB.prepare('SELECT fingerprint FROM creator_keys WHERE uid=? AND revoked=0').bind(user.uid).all()
    const list=keys.results.map(({fingerprint:fp})=>link(fp)+'<details><summary>Revoke this key</summary><form action="/revoke" method="post">'+hidden+'<input type="hidden" name="key" value="'+fp+'"><button>Revoke permanently</button></form></details>').join('')
    const account=page('Your signing keys','<h2>@'+esc(user.username)+'</h2><p>Discord ID '+user.uid+'</p>'+badge(user)+
      (admin?'<p><a href="/admin">Manage all signing keys</a></p>':'')+
      '<p><a href="/login">Refresh your Discord role</a></p>'+(list?'<hr>'+list:'')+
      '<hr><h2>Register a device</h2><p>1. Copy this one-time code into <b>Unity → Rycia → Package Exporter → Installation → Rycia Signed → Link Discord</b>. It expires 15 minutes after sign-in.</p><code>rycia1:'+user.uid+':'+user.challenge+'</code>'+
      '<p>2. Choose <b>Copy signed proof</b> in Unity. Paste only your own proof below. Never share your private key, password or identity.json.</p>'+
      '<form method="post" action="/register">' + hidden + '<label>Signed proof<textarea name="proof" rows="4" maxlength="3000" required autocomplete="off"></textarea></label>'+
      '<label><input type="checkbox" required name="consent" value="yes"> Publish my Discord username, ID, key fingerprint and current Creator endorsement for anyone with the fingerprint.</label><button>Register my key</button></form>'+
      '<small>Sign in again to refresh your role. Endorsement expires in 24 hours. Revocation removes your public identity and permanently marks the key revoked. Discord access tokens are discarded after sign-in.</small><form method="post" action="/logout">' + hidden + '<button>Sign out</button></form>')
    // no-referrer can turn the Origin of a same-origin form POST into "null".
    account.headers.set('Referrer-Policy','same-origin')
    return account
  }
  const forbidden=()=>page('Reload your signing keys','<p>This form could not be verified. Open My keys again in the same browser and resubmit the form.</p><a href="/account">Open My keys</a>',403)
  const origin=req.headers.get('Origin')
  const site=req.headers.get('Sec-Fetch-Site')
  if(req.method!=='POST' || (origin && origin!=='null' && origin!==BASE) ||
     (site && site!=='same-origin') || req.headers.get('Content-Type')?.split(';')[0].trim()!=='application/x-www-form-urlencoded')
    return forbidden()
  const reader=req.body?.getReader()
  if(!reader) return forbidden()
  let body=''
  const decoder=new TextDecoder()
  let size=0
  for(;;) {
    const {done,value}=await reader.read()
    if(done) break
    size+=value.byteLength
    if(size>8192) {
      await reader.cancel()
      return error('The form is too large. Paste only the signed proof from Unity.')
    }
    body+=decoder.decode(value,{stream:true})
  }
  const form=new URLSearchParams(body+decoder.decode())
  if(form.get('csrf')!==csrf) return forbidden()
  if(path==='/logout') {
    await env.DB.prepare('DELETE FROM sessions WHERE sid=?').bind(sid).run()
    return redirect(HOME,cookie('session','',0))
  }
  if(path==='/admin/revoke') {
    if(!admin) return response(null,403)
    const key=form.get('key')
    if(!fingerprint.test(key) || form.get('confirm')!=='yes') return error('Confirm the fingerprint before revoking.')
    const change=await env.DB.prepare('UPDATE creator_keys SET revoked=1,uid=NULL,username=NULL,endorsed_until=0 WHERE fingerprint=? AND revoked=0').bind(key).run()
    if(!change.meta.changes) return error('That key is no longer active.')
    return page('Key revoked','<p>This fingerprint is permanently revoked.</p><code>'+key+'</code><p><a href="/admin">Manage all signing keys</a></p>')
  }
  if(path==='/revoke') {
    const key=form.get('key')
    if(!fingerprint.test(key)) return error('Invalid key.')
    await env.DB.prepare("UPDATE creator_keys SET revoked=1,uid=NULL,username=NULL,endorsed_until=0 WHERE fingerprint=? AND uid=?").bind(key,user.uid).run()
    return redirect(BASE+'/account')
  }
  if(path!=='/register'||form.get('consent')!=='yes')return response(null,400)
  const fp=await verifyProof(form.get('proof'),user.uid,user.challenge)
  if(!fp)return error('The proof does not match this Discord session. Copy a fresh code and sign again in Unity.')
  const [added]=await env.DB.batch([
    env.DB.prepare('INSERT OR IGNORE INTO creator_keys(fingerprint,uid,username,endorsed_until) SELECT ?,uid,username,endorsed_until FROM sessions WHERE sid=? AND challenge=? AND expiry>? AND (SELECT count(*) FROM creator_keys WHERE uid=?)<10').bind(fp,sid,user.challenge,now(),user.uid),
    env.DB.prepare('UPDATE sessions SET challenge=? WHERE sid=? AND challenge=?').bind(nonce(),sid,user.challenge)
  ])
  if(added.meta.changes!==1)return error('This key is already registered or revoked, the code expired, or you have ten active keys.')
  return redirect(BASE+'/account')
}
export default { async fetch(req,env) {
  try {return await handle(req,env)} catch {return page('Service unavailable','<p>Try again later. No verification result is available.</p>',503)}
}}
