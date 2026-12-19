import worker from './worker.mjs'
import schema from './schema.sql'

export class CreatorRegistry {
  constructor(ctx, env) {
    const sql = ctx.storage.sql
    sql.exec(schema)
    this.env = {
      DISCORD_CLIENT_SECRET: env.DISCORD_CLIENT_SECRET,
      DISCORD_BOT_TOKEN: env.DISCORD_BOT_TOKEN,
      ADMIN_DISCORD_ID: env.ADMIN_DISCORD_ID?.trim(),
      DB: {
        prepare: statement => ({
          bind(...args) {
            const query = () => sql.exec(statement, ...args)
            return {
              first: () => query().toArray()[0],
              all: () => ({results: query().toArray()}),
              run: () => ({meta: {changes: query().rowsWritten > 0 ? 1 : 0}})
            }
          }
        }),
        batch: rows => ctx.storage.transactionSync(() => rows.map(row => row.run()))
      }
    }
  }
  fetch(req) { return worker.fetch(req, this.env) }
}

export default {
  fetch(req, env) {
    return env.REGISTRY.get(env.REGISTRY.idFromName('identity-v1')).fetch(req)
  }
}
