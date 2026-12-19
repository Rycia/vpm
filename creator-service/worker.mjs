const APP = '1583555585692016694'
const GUILD = '809674432901152779'
const ROLE = '809675050390781952'
const BLACKLIST = '1583727728862171176'
const SUPPORT = '1536667481878302800'
const ADMIN = '809675160633868318'
const snowflake = /^[0-9]{17,20}$/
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
function response(body, status=200, extra={},scriptNonce='') {
  return new Response(body,{status,headers:{'Content-Type':'text/html;charset=utf-8','Cache-Control':'no-store','Referrer-Policy':'no-referrer',
    'X-Content-Type-Options':'nosniff','X-Frame-Options':'DENY','Content-Security-Policy':"default-src 'none'; "+(scriptNonce?"script-src 'nonce-"+scriptNonce+"'; ":"")+"style-src 'unsafe-inline'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'",...extra}})
}
const copyScript = `
for (const button of document.querySelectorAll('.copy-value')) {
  let timer
  button.addEventListener('click', async () => {
    clearTimeout(timer)
    const row = button.parentElement
    const message = row.querySelector('[role=status]')
    message.className = ''
    message.textContent = ''
    try {
      await navigator.clipboard.writeText(row.querySelector('code').textContent)
      button.textContent = 'Copied'
      message.className = 'success'
      message.textContent = 'Copied to clipboard.'
    } catch {
      button.textContent = 'Retry'
      message.textContent = 'Copy blocked. Allow clipboard access or reveal and copy manually.'
    }
    timer = setTimeout(() => { button.textContent = 'Copy' }, 2000)
  })
}
`
function page(title,body,status=200) {
  const scriptNonce=nonce()
  return response('<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>'+esc(title)+' · Rycia</title><style>body{background:radial-gradient(ellipse at top,#192b41,#0c0e16 70%);background-attachment:fixed;color:#f4f6ff;font:17px/1.55 system-ui;margin:5vh auto;width:min(670px,91%)}main{border:1px solid #384458;border-radius:20px;padding:clamp(18px,4vw,36px);background:#141925;margin:24px 0}h1{font-size:clamp(28px,5vw,38px);line-height:1.2;margin:0 0 20px;letter-spacing:-.04em}h2{font-size:21px}a,strong{color:#73e7fc}p{color:#c5ccdf}code,textarea{background:#0b101c;color:#deeafe;display:block;width:100%;box-sizing:border-box;border:1px solid #41506a;border-radius:9px;padding:12px;overflow-wrap:anywhere;font-size:15px;user-select:all}button{background:#73e7fc;color:#101425;font-weight:bold;font-size:16px;border:none;border-radius:10px;padding:12px 18px;cursor:pointer}hr{border:0;border-top:1px solid #384458;margin:24px 0}small{color:#abb3c9}summary{cursor:pointer}form{margin:16px 0}label{display:block;margin:14px 0}a{overflow-wrap:anywhere}.value-row{display:grid;grid-template-columns:minmax(0,1fr) 67px;align-items:center;gap:0 6px;margin:12px 0;background:#0b101c;border:1px solid #41506a;border-radius:9px;padding-right:7px}.copy-value{padding:5px 0;font:600 14px system-ui;color:#91edff;background:#203444;border-radius:7px}.copy-value:hover{background:#294a60}.value-row small{grid-column:1/-1;color:#ffdc93;padding:0 8px 6px}.value-row small:empty{display:none}.value-row small.success{position:absolute;clip-path:inset(50%);width:1px;height:1px;overflow:hidden}.masked summary span{overflow:hidden;white-space:nowrap}.masked{position:relative;box-sizing:border-box;height:46px;margin:0;min-width:0;border-radius:9px;background:#0b101c;font:15px monospace;color:#deeafe}.masked summary{display:flex;align-items:center;justify-content:space-between;gap:4px;padding:0 0 0 8px;height:46px;list-style:none}.masked summary::-webkit-details-marker{display:none}.masked summary:focus-visible{outline:2px solid #73e7fc;outline-offset:3px;border-radius:8px}.masked b{padding:5px 8px;background:#73e7fc;color:#101425;border-radius:7px;font:600 14px system-ui}.masked b:hover{background:#a2f2ff}.masked[open] summary{position:absolute;right:0;top:0}.masked[open] summary span,.masked[open] .reveal,.masked:not([open]) .hide{display:none}.masked code{display:block;width:calc(100% - 58px);margin:0;padding:0 0 0 12px;line-height:36px;height:46px;font-size:14px;white-space:nowrap;overflow-x:auto;scrollbar-width:thin;border:0;background:none}.masked code:focus-visible{outline:2px solid #73e7fc}.identity{display:flex;align-items:center;gap:8px;flex-wrap:wrap;overflow-wrap:anywhere;margin-bottom:4px}.identity+p{margin-top:0;color:#abb3c9;font-size:14px}.role{font:600 13px/1.5 system-ui;padding:3px 10px;border-radius:20px;background:#29344a;color:#dbe5fa}.role.creator{background:#103e40;color:#7ef0df}.role.blocked{background:#511e2b;color:#ffb0bb}.role.staff{background:#35295a;color:#d6c3ff}.role.unknown{background:#493416;color:#ffdc93}</style><body><a href="'+HOME+'">← Rycia’s Package Exporter</a><main><h1>'+esc(title)+'</h1>'+body+'</main><script nonce="'+scriptNonce+'">'+copyScript+'</script></body></html>',status,{},scriptNonce)
}
const redirect = (url,token) => response(null,303,{'Location':url,...(token?{'Set-Cookie':token}:{})})
const error = text => page('Couldn’t complete this step','<p>'+esc(text)+'</p><a href="/account">Return to your keys</a>',400)
const login = staff => page('Creator sign-in','<p>Use Discord to manage your signing keys. You can register without joining House of the Wolf.</p><a href="/login'+(staff?'?dashboard=1':'')+'">Continue with Discord →</a>')
const badge = row => row.endorsed_until > now() ? '<strong>Verified Creator · House of the Wolf</strong><p>Rycia recognizes this account as a creator. Role checked within the past 24 hours. This does not certify package contents.</p>' : '<p>Discord account confirmed. You can use Rycia Signed without the Creator role.</p>'
// Native disclosure keeps each value independently hidden without client scripts.
function masked(value,linked=false) {
  const preview=value.startsWith('rycia1:') ? value.split(':')[1].slice(0,5) : value.slice(0,4)
  const code='<code tabindex="0">'+esc(value)+'</code>'
  return '<div class="value-row"><details class="masked"><summary><span>'+esc(preview)+'••••••••</span>'+
    '<b class="reveal">Reveal</b><b class="hide">Hide</b></summary>'+
    (linked?'<a href="/keys/'+value+'">'+code+'</a>':code)+'</details>'+
    '<button type="button" class="copy-value" title="Copy full '+(linked || fingerprint.test(value)?'fingerprint':'registration code')+'">Copy</button><small role="status"></small></div>'
}
const link = fp => masked(fp,true)
// Check current membership even when the key holder is signed out.
async function access(env,uid,signal) {
  if(!snowflake.test(uid)) throw Error('Invalid Discord ID')
  if(uid===env.ADMIN_DISCORD_ID) return {owner:true,admin:true,support:true}
  if(!env.DISCORD_BOT_TOKEN) throw Error('Missing role checker')
  const result=await fetch(API+'/guilds/'+GUILD+'/members/'+uid,{
    headers:{Authorization:'Bot '+env.DISCORD_BOT_TOKEN.trim()},redirect:'manual',signal:signal ?? AbortSignal.timeout(6000)
  })
  const member=await result.json()
  // Only Unknown Member permits nonmember access. Fail closed on outages or bot errors.
  if(uid!==APP && result.status===404 && member.code===10007) return {}
  if(!result.ok || member.user?.id!==uid || !Array.isArray(member.roles)) throw Error('Role check unavailable')
  if(member.roles.includes(BLACKLIST)) return {blocked:true}
  if(member.pending) return {}
  const admin=member.roles.includes(ADMIN)
  return {admin,support:admin || member.roles.includes(SUPPORT),creator:member.roles.includes(ROLE)}
}

function accountBadges(roles) {
  const pill=(style,label)=>'<span class="role '+style+'">'+label+'</span>'
  if(!roles) return pill('unknown','Status unavailable')
  if(roles.owner) return pill('staff','Owner')
  if(roles.blocked) return pill('blocked','Blacklisted')
  let labels=roles.creator ? pill('creator','Creator') : ''
  if(roles.admin) labels+=pill('staff','Admin')
  else if(roles.support) labels+=pill('staff','Support')
  return labels || pill('normal','Normal user')
}

// Bound dashboard latency and avoid repeating lookups for multiple device keys.
// Display results never authorize actions or replace the live signing checks.
async function dashboardBadges(env,rows) {
  const ids=[...new Set(rows.map(row=>row.uid))]
  const badges=new Map()
  const signal=AbortSignal.timeout(4500)
  async function load() {
    while(ids.length && !signal.aborted) {
      const uid=ids.shift()
      try { badges.set(uid,accountBadges(await access(env,uid,signal))) }
      catch { badges.set(uid,accountBadges(null)) }
    }
  }
  await Promise.all([load(),load(),load()])
  return badges
}

async function discordLogin(req,env,url) {
  const state = read(req,'oauth')
  if (!state || !/^(?:staff-)?[a-f0-9]{64}$/.test(state) || state !== url.searchParams.get('state') || !url.searchParams.get('code')) return error('Sign-in expired or was cancelled. Start again.')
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
  const r=redirect(BASE+(state.startsWith('staff-')?'/admin':'/account'),cookie('session',token,900))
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
    const lookup=()=>env.DB.prepare('SELECT k.*,h.owner_only FROM creator_keys k LEFT JOIN holds h USING(fingerprint) WHERE k.fingerprint=?').bind(fp).first()
    let row=await lookup()
    let suspended=false
    if(row && !row.revoked) {
      const roles=await access(env,row.uid)
      // A permanent revocation or hold can occur while awaiting Discord.
      row=await lookup()
      suspended=!row.revoked && !!(roles.blocked || row.owner_only!=null)
      if(!roles.owner && !roles.creator) row.endorsed_until=0
    }
    if(api) {
      const status=!row ? 'unregistered' : (row.revoked || suspended) ? 'revoked' : 'linked'
      // Existing Unity versions recognize revoked and block the key.
      const record={fingerprint:fp,status}
      if(suspended) record.suspended=true
      if(status==='linked') {
        record.username=row.username
        record.creatorSeconds=Math.max(0,row.endorsed_until-now())
      }
      return response(JSON.stringify(record),200,{'Content-Type':'application/json; charset=utf-8'})
    }
    if(!row) return page('Unregistered signing key','<p>This key has no Discord identity on file.</p>'+masked(fp),404)
    if(suspended) return page('Signing key suspended','<p>This key is temporarily blocked. Check again after the suspension ends.</p>'+masked(fp))
    if(row.revoked) return page('Revoked key','<p>Do not install packages signed with this key. Ask the creator for a new copy.</p>'+masked(fp))
    return page('Discord-linked signing key','<h2>@'+esc(row.username)+'</h2><p>Discord ID '+esc(row.uid)+'</p>'+badge(row)+'<hr><p>Compare the full SHA-256 fingerprint with the one shown by your importer.</p>'+masked(fp)+'<p>This record confirms who registered the key. It cannot check the file on your computer.</p>')
  }
  if(!env.DISCORD_CLIENT_SECRET) return page('Discord sign-in is being set up','<p>Registration is temporarily unavailable. You can already generate and use a local key in the exporter.</p>',503)
  if(req.method==='GET' && path==='/login') {
    const state=(url.searchParams.get('dashboard')==='1'?'staff-':'')+nonce()
    return redirect('https://discord.com/oauth2/authorize?'+new URLSearchParams({client_id:APP,response_type:'code',redirect_uri:BASE+'/callback',scope:'identify guilds.members.read',state}),cookie('oauth',state,300))
  }
  if(req.method==='GET' && path==='/callback') return discordLogin(req,env,url)
  const token=read(req,'session')
  if(!token || !fingerprint.test(token)) return login(path==='/admin')
  const sid=await hash(enc.encode(token))
  const user=await env.DB.prepare('SELECT * FROM sessions WHERE sid=? AND expiry>?').bind(sid,now()).first()
  if(!user) return login(path==='/admin')
  const csrf=await hash(enc.encode('rycia-form-v1:'+sid))
  const permissions=()=>access(env,user.uid)
  const hidden='<input type="hidden" name="csrf" value="'+csrf+'">'
  const ownerStatus=async ()=>{
    try {
      await access(env,APP)
      const result=await fetch(API+'/guilds/'+GUILD+'/roles',{
        headers:{Authorization:'Bot '+env.DISCORD_BOT_TOKEN.trim()},redirect:'manual',signal:AbortSignal.timeout(5000)
      })
      if(!result.ok) throw Error()
      const roles=await result.json()
      const missing=Object.entries({Creator:ROLE,Blacklisted:BLACKLIST,Admin:ADMIN,Support:SUPPORT})
        .filter(([,id])=>!roles.some(role=>role.id===id)).map(([name])=>name)
      return missing.length ? '<p>Missing Discord roles - '+missing.join(', ')+'</p>' : '<p><strong>Discord connected · All four roles found</strong></p>'
    } catch { return '<p>Could not confirm the Discord bot and roles. Check bot membership and the Worker secret.</p>' }
  }
  const dashboard=async (roles,uid='')=>{
    if(!roles.support) return page('Dashboard access required','<p>This Discord account does not currently have dashboard access. Check your account and House of the Wolf roles.</p><p><a href="/login?dashboard=1">Sign in again</a> · <a href="/account">My keys</a></p>',403)
    const after=url.searchParams.get('after') || ''
    if(after && !fingerprint.test(after)) return error('Invalid page.')
    const title=roles.owner?'Owner':roles.admin?'Admin':'Support'
    const intro='<a href="/account">My keys</a><form method="post" action="/admin/find">'+hidden+
      '<label>Discord user ID <input required name="uid" inputmode="numeric" pattern="[0-9]{17,20}" value="'+uid+'"></label><button>Find keys</button></form>'
    if(!uid && !roles.admin) return page(title+' dashboard',intro+'<p>Look up signing keys by Discord ID. Reveal and open a fingerprint to check its current status.</p>')
    const query='SELECT k.*,h.owner_only FROM creator_keys k LEFT JOIN holds h USING(fingerprint) WHERE k.revoked=0 AND '
    const {results}=uid ? await env.DB.prepare(query+'k.uid=? ORDER BY k.fingerprint').bind(uid).all()
      : await env.DB.prepare(query+'k.fingerprint>? ORDER BY k.fingerprint LIMIT 26').bind(after).all()
    const action=(key,path,label)=>'<details><summary>'+label+'</summary><form method="post" action="/admin/'+path+'">'+hidden+
      '<input type="hidden" name="key" value="'+key+'"><label><input type="checkbox" required name="confirm" value="yes"> I checked the fingerprint above.</label><button>'+label+'</button></form></details>'
    const visible=results.slice(0,25)
    const [badges,health]=roles.owner ? await Promise.all([dashboardBadges(env,visible),ownerStatus()]) : [null,'']
    const rows=visible.map(row=>{
      const status=badges ? (badges.get(row.uid) ?? accountBadges(null)) : ''
      let html='<hr><h2 class="identity">@'+esc(row.username)+status+'</h2><p>Discord ID '+esc(row.uid)+'</p>'+link(row.fingerprint)
      if(row.owner_only!=null) html+='<p>Manually suspended</p>'
      if(roles.owner || (roles.admin && row.uid!==env.ADMIN_DISCORD_ID && !row.owner_only)) {
        html+=row.owner_only==null?action(row.fingerprint,'suspend','Suspend key'):action(row.fingerprint,'restore','Remove manual suspension')
      }
      if(roles.owner) html+=action(row.fingerprint,'revoke','Revoke permanently')
      return html
    }).join('')
    return page(title+' dashboard',intro+health+'<p>Reveal and open a fingerprint to check live status. Removing a manual suspension leaves Discord restrictions in place. Permanent revocation cannot be undone.</p>'+
      (rows||'<p>No matching keys.</p>')+(results.length>25?'<hr><a href="/admin?after='+results[24].fingerprint+'">Next page →</a>':''))
  }
  if(req.method==='GET' && path==='/admin') return dashboard(await permissions())
  if(req.method==='GET' && path==='/account') {
    const roles=await permissions()
    if(!roles.owner && !roles.creator) user.endorsed_until=0
    const keys=await env.DB.prepare('SELECT fingerprint FROM creator_keys WHERE uid=? AND revoked=0').bind(user.uid).all()
    const list=keys.results.map(({fingerprint:fp})=>link(fp)+'<details><summary>Revoke this key</summary><form action="/revoke" method="post">'+hidden+'<input type="hidden" name="key" value="'+fp+'"><button>Revoke permanently</button></form></details>').join('')
    const dashboardButton=roles.support?'<hr><form action="/admin" method="get"><button type="submit">Admin Dashboard</button></form>':''
    const account=page('Your signing keys','<h2>@'+esc(user.username)+'</h2><p>Discord ID '+user.uid+'</p>'+(roles.blocked?'<p>Your signing keys are suspended while you have the Blacklisted role. Registration is paused.</p>':badge(user))+
      (roles.support?'<p><a href="/admin">'+(roles.owner?'Owner dashboard · Manage all signing keys':roles.admin?'Admin dashboard':'Support dashboard')+'</a></p>':'')+
      '<p><a href="/login">Refresh your Discord role</a></p>'+(list?'<hr>'+list:'')+
      (roles.blocked?'':'<hr><h2>Register a device</h2><p>1. Copy this one-time code and paste it into <b>Unity → Rycia → Package Exporter → Installation → Rycia Signed → Link Discord</b>. It expires 15 minutes after sign-in.</p>'+masked('rycia1:'+user.uid+':'+user.challenge)+''+
      '<p>2. Choose <b>Copy signed proof</b> in Unity. Paste only your own proof below. Never share your private key, password or identity.json.</p>'+
      '<form method="post" action="/register">' + hidden + '<label>Signed proof<textarea name="proof" rows="4" maxlength="3000" required autocomplete="off"></textarea></label>'+
      '<label><input type="checkbox" required name="consent" value="yes"> Publish my Discord username, ID, key fingerprint and current Creator endorsement for anyone with the fingerprint.</label><button>Register my key</button></form>')+
      '<small>Sign in again to refresh your role. Endorsement expires in 24 hours. Revocation removes your public identity and permanently marks the key revoked. Discord access tokens are discarded after sign-in.</small><form method="post" action="/logout">' + hidden + '<button>Sign out</button></form>'+dashboardButton)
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
  if(path==='/admin/find') {
    const uid=form.get('uid')?.trim()
    if(!snowflake.test(uid)) return error('Enter a valid Discord ID.')
    return dashboard(await permissions(),uid)
  }
  if(path==='/admin/suspend' || path==='/admin/restore') {
    const key=form.get('key')
    if(!fingerprint.test(key) || form.get('confirm')!=='yes') return error('Confirm the fingerprint first.')
    const roles=await permissions()
    if(!roles.admin || !env.ADMIN_DISCORD_ID) return response(null,403)
    const row=await env.DB.prepare('SELECT uid FROM creator_keys WHERE fingerprint=? AND revoked=0').bind(key).first()
    if(!row || (!roles.owner && row.uid===env.ADMIN_DISCORD_ID)) return response(null,403)
    const change=path==='/admin/suspend'
      ? await env.DB.prepare('INSERT OR IGNORE INTO holds(fingerprint,owner_only) SELECT fingerprint,? FROM creator_keys WHERE fingerprint=? AND revoked=0').bind(+!!roles.owner,key).run()
      : await env.DB.prepare('DELETE FROM holds WHERE fingerprint=? AND owner_only<=?').bind(key,+!!roles.owner).run()
    if(!change.meta.changes) return error('This action is unavailable. Refresh the dashboard.')
    return redirect(BASE+'/admin')
  }
  if(path==='/admin/revoke') {
    if(user.uid!==env.ADMIN_DISCORD_ID) return response(null,403)
    const key=form.get('key')
    if(!fingerprint.test(key) || form.get('confirm')!=='yes') return error('Confirm the fingerprint before revoking.')
    const change=await env.DB.prepare('UPDATE creator_keys SET revoked=1,uid=NULL,username=NULL,endorsed_until=0 WHERE fingerprint=? AND revoked=0').bind(key).run()
    if(!change.meta.changes) return error('That key is no longer active.')
    return page('Key revoked','<p>This fingerprint is permanently revoked.</p>'+masked(key)+'<p><a href="/admin">Manage all signing keys</a></p>')
  }
  if(path==='/revoke') {
    const key=form.get('key')
    if(!fingerprint.test(key)) return error('Invalid key.')
    await env.DB.prepare("UPDATE creator_keys SET revoked=1,uid=NULL,username=NULL,endorsed_until=0 WHERE fingerprint=? AND uid=?").bind(key,user.uid).run()
    return redirect(BASE+'/account')
  }
  if(path!=='/register'||form.get('consent')!=='yes')return response(null,400)
  if((await permissions()).blocked) return page('Registration suspended','<p>Registration is paused while you have the Blacklisted role.</p>',403)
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
