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
  let roles=[], account=id
  env.ADMIN_DISCORD_ID='987654321012345678'
  t.mock.method(globalThis,'fetch',async (url,opts)=>{
    assert.equal(opts.redirect,'manual')
    if(url.endsWith('/oauth2/token'))return Response.json({access_token:'mock'})
    if(url.endsWith('/@me'))return Response.json({id:account,username:'test_user'})
    assert.ok(url.endsWith('/@me/guilds/809674432901152779/member'))
    return Response.json({roles})
  })
  let cookie='',csrf=''
  const get=path=>worker.fetch(new Request(base+path,{headers:{cookie}}),env)
  const post=(path,form,origin=base,site='same-origin')=>{
    const body=new URLSearchParams({csrf,...form})
    return worker.fetch(new Request(base+path,{method:'POST',headers:{origin,cookie,'Sec-Fetch-Site':site},body}),env)
  }
  async function login(){
    const start=await get('/login')
    const state=new URL(start.headers.get('Location')).searchParams.get('state')
    cookie=start.headers.get('Set-Cookie').split(';')[0]
    assert.equal((await get('/callback?code=mock&state=bad')).status,400)
    const done=await get('/callback?code=mock&state='+state)
    assert.equal(done.status,303)
    cookie=done.headers.get('Set-Cookie').split(';')[0]
    const account=await get('/account')
    assert.equal(account.headers.get('Referrer-Policy'),'same-origin')
    const html=await account.text()
    csrf=html.match(/name="csrf" value="([a-f0-9]{64})"/)[1]
    return html.match(/rycia1:\d+:([a-f0-9]{64})/)[1]
  }
  const code=await login()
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
  const lookup=async()=> (await get('/keys/'+fp)).text()
  assert.equal((await identity()).creatorSeconds,0)
  assert.equal((await identity()).status,'linked')
  assert.equal((await get('/admin')).status,403)
  roles=['809675050390781952']
  await login()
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
  account=env.ADMIN_DISCORD_ID
  await login()
  assert.match(await (await get('/admin')).text(),/member/)
  assert.equal((await post('/admin/revoke',{key:other})).status,400)
  assert.equal((await post('/admin/revoke',{key:other,confirm:'yes',csrf:'invalid'})).status,403)
  assert.equal((await post('/admin/revoke',{key:other,confirm:'yes'})).status,200)
  assert.equal((await (await get('/api/keys/'+other)).json()).status,'revoked')
  db.close()
})
