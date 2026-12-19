import { test } from 'node:test'
import assert from 'node:assert/strict'
import { DatabaseSync } from 'node:sqlite'
import { readFileSync } from 'node:fs'
import { generateKeyPairSync, sign, createHash } from 'node:crypto'
import worker, { verifyProof } from './worker.mjs'

const base = 'https://rycia-creators.ryciasoulblight.workers.dev'
const id='123456789012345678', challenge='a'.repeat(64)
const {publicKey,privateKey} = generateKeyPairSync('rsa',{modulusLength:3072})
const modulus=Buffer.from(publicKey.export({format:'jwk'}).n,'base64url')
const fp=createHash('sha256').update(modulus).digest('hex')
function proof(code, discordId=id) {
  const data=Buffer.from(JSON.stringify({purpose:'rycia-vpm-register-v1',discordId,challenge:code,createdUtc:new Date().toISOString()}))
  return JSON.stringify({manifest:data.toString('base64'),modulus:modulus.toString('base64'),signature:sign('sha256',data,privateKey).toString('base64')})
}
test('proof binds the RSA key, Discord ID, purpose and challenge', async()=>{
  const valid=proof(challenge)
  assert.equal(await verifyProof(valid,id,challenge),fp)
  for (const args of [[valid,'555',challenge],[valid,id,'0'.repeat(64)],['{}',id,challenge],[valid.replace(/"signature":"..?/,'"signature":"//'),id,challenge]])
    assert.equal(await verifyProof(...args),null)
})
test('OAuth state, consent, role checks, registration and revocation',async t=>{
  const db=new DatabaseSync(':memory:')
  db.exec(readFileSync(new URL('./schema.sql',import.meta.url),'utf8'))
  const env={DISCORD_CLIENT_SECRET:'mock',DB:{
    prepare:sql=>({bind:(...values)=>{const q=db.prepare(sql);return {
      first:()=>q.get(...values),all:()=>({results:q.all(...values)}),run:()=>({meta:q.run(...values)})
    }}}),batch:rows=>rows.map(row=>row.run())
  }}
  let roles=[], account=id, failure=0
  let lookups=0
  env.DISCORD_BOT_TOKEN='mockbot'
  env.ADMIN_DISCORD_ID='987654321012345678'
  t.mock.method(globalThis,'fetch',async (url,opts)=>{
    assert.equal(opts.redirect,'manual')
    if(url.endsWith('/oauth2/token'))return Response.json({access_token:'mock'})
    if(url.endsWith('/@me'))return Response.json({id:account,username:'test_user'})
    if(url.endsWith('/roles')) {
      assert.equal(opts.headers.Authorization,'Bot mockbot')
      return Response.json(['809675050390781952','1583727728862171176','1536667481878302800','809675160633868318'].map(id=>({id})))
    }
    if(url.includes('/members/')) {
      assert.equal(opts.headers.Authorization,'Bot mockbot')
      if(failure) return Response.json({code:failure},{status:failure===429?429:404})
      const uid=url.split('/').pop()
      if(uid===id) lookups++
      return Response.json({user:{id:uid},roles:uid===id?roles:[]})
    }
    assert.ok(url.endsWith('/@me/guilds/809674432901152779/member'))
    return Response.json({roles})
  })
  let cookie='',csrf=''
  const get=path=>worker.fetch(new Request(base+path,{headers:{cookie}}),env)
  const post=(path,form,origin=base,site='same-origin')=>{
    const body=new URLSearchParams({csrf,...form})
    return worker.fetch(new Request(base+path,{method:'POST',headers:{origin,cookie,'Sec-Fetch-Site':site},body}),env)
  }
  async function login(staff=false){
    const start=await get(staff?'/login?dashboard=1':'/login')
    const state=new URL(start.headers.get('Location')).searchParams.get('state')
    cookie=start.headers.get('Set-Cookie').split(';')[0]
    assert.equal((await get('/callback?code=mock&state=bad')).status,400)
    const done=await get('/callback?code=mock&state='+state)
    assert.equal(done.status,303)
    assert.equal(done.headers.get('Location'),base+(staff?'/admin':'/account'))
    cookie=done.headers.get('Set-Cookie').split(';')[0]
    const account=await get('/account')
    assert.equal(account.headers.get('Referrer-Policy'),'same-origin')
    const html=await account.text()
    csrf=html.match(/name="csrf" value="([a-f0-9]{64})"/)[1]
    return html.match(/rycia1:\d+:([a-f0-9]{64})/)[1]
  }
  assert.match(await (await get('/admin')).text(),/login\?dashboard=1/)
  const code=await login()
  const button=async()=> (await (await get('/account')).text()).includes('>Admin Dashboard</button>')
  assert.equal(await button(),false)
  const identity=async()=>{
    const result=await get('/api/keys/'+fp)
    assert.equal(result.headers.get('cache-control'),'no-store')
    return result.json()
  }
  assert.deepEqual(await identity(),{fingerprint:fp,status:'unregistered'})
  assert.equal((await get('/api/keys/bad')).status,404)
  const data={proof:proof(code),consent:'yes'}
  assert.equal((await post('/register',data,'https://example.org')).status,403)
  assert.equal((await post('/register',{proof:data.proof})).status,400)
  assert.equal((await post('/register',{...data,csrf:''},'null')).status,403)
  assert.equal((await post('/register',data,'null','cross-site')).status,403)
  assert.equal((await post('/register',{...data,proof:'x'.repeat(9000)})).status,400)
  assert.equal((await post('/register',data,'null')).status,303)
  assert.equal((await post('/register',data)).status,400)
  function checkMask(html,value,preview=value.slice(0,4)){
    const prefix='<details class="masked"><summary><span>'+preview+'••••••••</span>'
    assert.ok(html.includes(prefix))
    assert.equal(html.match(/class="copy-value"/g).length,html.match(/<details class="masked">/g).length)
    assert.ok(html.includes('title="Copy full '+(value.startsWith('rycia1:')?'registration code':'fingerprint')+'">Copy</button>'))
    assert.ok(html.includes('>Reveal</b><b class="hide">Hide</b></summary>'))
    const full='<code tabindex="0">'+value+'</code>'
    assert.ok(html.includes(full))
    assert.ok(!html.replace(/<details class="masked">.*?<\/details>/gs,'').includes(full))
  }
  const accountResponse=await get('/account')
  const accountHtml=await accountResponse.text()
  const scriptNonce=accountHtml.match(/<script nonce="([a-f0-9]{64})">/)[1]
  assert.ok(accountResponse.headers.get('Content-Security-Policy').includes("script-src 'nonce-"+scriptNonce+"'"))
  checkMask(accountHtml,fp)
  assert.ok(accountHtml.includes('<a href="/keys/'+fp+'">'))
  checkMask(accountHtml,accountHtml.match(/rycia1:[0-9]+:[a-f0-9]{64}/)[0],id.slice(0,5))
  const lookup=async()=> (await get('/keys/'+fp)).text()
  assert.equal((await identity()).creatorSeconds,0)
  assert.equal((await identity()).status,'linked')
  assert.equal((await get('/admin')).status,403)
  roles=['809675050390781952']
  await login()
  checkMask(await lookup(),fp)
  assert.match(await lookup(),/Verified Creator · House of the Wolf/)
  assert.equal((await post('/admin/revoke',{key:fp,confirm:'yes'})).status,403)
  const linked=await identity()
  assert.equal(linked.status,'linked')
  assert.equal(linked.username,'test_user')
  assert.ok(linked.creatorSeconds>0 && linked.creatorSeconds<=86400)
  db.exec('UPDATE creator_keys SET endorsed_until=1')
  assert.equal((await identity()).creatorSeconds,0)
  assert.equal((await identity()).status,'linked')
  roles=['12345678901234567']
  await login()
  assert.doesNotMatch(await lookup(),/Creator · House of the Wolf/)
  assert.equal((await identity()).creatorSeconds,0)
  assert.equal((await post('/revoke',{key:fp})).status,303)
  assert.match(await lookup(),/Revoked key/)
  assert.deepEqual(await identity(),{fingerprint:fp,status:'revoked'})
  assert.doesNotMatch(await lookup(),/test_user/)
  assert.equal((await post('/register',{proof:proof(await login()),consent:'yes'})).status,400)
  const other='a'.repeat(64)
  db.prepare('INSERT INTO creator_keys(fingerprint,uid,username,endorsed_until) VALUES(?,?,?,0)').run(other,id,'member')
  const action={key:other,confirm:'yes'}
  const read=async key=>(await get('/api/keys/'+key)).json()
  const rootKey='b'.repeat(64)
  db.prepare('INSERT INTO creator_keys(fingerprint,uid,username,endorsed_until) VALUES(?,?,?,0)').run(rootKey,env.ADMIN_DISCORD_ID,'owner')
  const black='1583727728862171176', admin='809675160633868318', support='1536667481878302800'
  roles=[black,admin,support]
  assert.equal(await button(),false)
  assert.deepEqual(await read(other),{fingerprint:other,status:'revoked',suspended:true})
  assert.deepEqual(await read(fp),{fingerprint:fp,status:'revoked'})
  assert.equal((await get('/admin')).status,403)
  assert.equal((await post('/register',data)).status,403)
  assert.doesNotMatch(await (await get('/account')).text(),/Register a device/)
  roles=[support]
  assert.equal(await button(),true)
  assert.equal((await read(other)).status,'linked')
  assert.doesNotMatch(await (await get('/admin')).text(),/member|owner/)
  const found=await (await post('/admin/find',{uid:id})).text()
  checkMask(found,other)
  assert.match(found,/member/)
  assert.doesNotMatch(found,/class="role /)
  assert.doesNotMatch(found,/owner|Suspend key|Revoke permanently/)
  assert.equal((await post('/admin/suspend',action)).status,403)
  const third='c'.repeat(64)
  db.prepare('INSERT INTO creator_keys(fingerprint,uid,username,endorsed_until) VALUES(?,?,?,0)').run(third,'123456789012345679','third')
  roles=[admin]
  assert.equal((await post('/admin/suspend',{...action,key:third})).status,303)
  assert.equal((await read(third)).suspended,true)
  assert.equal((await post('/admin/restore',{...action,key:third})).status,303)
  assert.equal((await read(third)).status,'linked')
  assert.equal(await button(),true)
  assert.match(await (await get('/admin')).text(),/Suspend key/)
  assert.equal((await post('/admin/revoke',action)).status,403)
  assert.equal((await post('/admin/suspend',{...action,key:rootKey})).status,403)
  assert.equal((await post('/admin/suspend',action)).status,303)
  assert.equal((await read(other)).suspended,true)
  roles=[]
  assert.equal((await post('/admin/restore',action)).status,403)
  roles=[admin]
  assert.equal((await post('/admin/restore',action)).status,303)
  assert.equal((await read(other)).status,'linked')
  failure=10007
  assert.equal((await read(other)).status,'linked')
  assert.equal((await get('/admin')).status,403)
  for(failure of [10004,429]) assert.equal((await get('/api/keys/'+other)).status,503)
  failure=0
  account=env.ADMIN_DISCORD_ID
  await login()
  assert.equal((await post('/admin/suspend',action)).status,303)
  account=id
  await login()
  assert.equal((await post('/admin/restore',action)).status,400)
  account=env.ADMIN_DISCORD_ID
  roles=[black]
  await login(true)
  assert.equal(await button(),true)
  db.prepare('INSERT INTO creator_keys(fingerprint,uid,username,endorsed_until) VALUES(?,?,?,0)').run('d'.repeat(64),id,'second_device')
  lookups=0
  const ownerPanel=await (await get('/admin')).text()
  checkMask(ownerPanel,other)
  checkMask(ownerPanel,rootKey)
  assert.equal(lookups,1)
  assert.equal(ownerPanel.match(/>Blacklisted<\/span>/g).length,2)
  assert.match(ownerPanel,/>Owner<\/span>/)
  assert.match(ownerPanel,/>Normal user<\/span>/)
  assert.match(ownerPanel,/Manually suspended/)
  roles=['809675050390781952',support]
  const creatorPanel=await (await post('/admin/find',{uid:id})).text()
  assert.match(creatorPanel,/>Creator<\/span>/)
  assert.match(creatorPanel,/>Support<\/span>/)
  roles=[admin]
  assert.match(await (await get('/admin')).text(),/>Admin<\/span>/)
  assert.match(ownerPanel,/test_user/)
  assert.match(ownerPanel,/All four roles found/)
  failure=429
  const offline=await (await get('/admin')).text()
  assert.match(offline,/Could not confirm the Discord bot/)
  assert.match(offline,/>Status unavailable<\/span>/)
  assert.doesNotMatch(offline,/>Normal user<\/span>/)
  failure=0
  assert.equal((await post('/admin/revoke',{key:other})).status,400)
  assert.equal((await post('/admin/revoke',{key:other,confirm:'yes',csrf:'invalid'})).status,403)
  assert.equal((await post('/admin/revoke',{key:other,confirm:'yes'})).status,200)
  assert.equal((await (await get('/api/keys/'+other)).json()).status,'revoked')
  roles=[]
  assert.deepEqual(await read(other),{fingerprint:other,status:'revoked'})
  db.close()
})
