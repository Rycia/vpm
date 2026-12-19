CREATE TABLE IF NOT EXISTS sessions (
 sid TEXT PRIMARY KEY, uid TEXT NOT NULL, username TEXT NOT NULL,
 challenge TEXT NOT NULL, expiry INTEGER NOT NULL, endorsed_until INTEGER NOT NULL
);
CREATE INDEX IF NOT EXISTS expiry ON sessions(expiry);
CREATE TABLE IF NOT EXISTS creator_keys (
 fingerprint TEXT PRIMARY KEY, uid TEXT, username TEXT, endorsed_until INTEGER NOT NULL,
 revoked INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS by_owner ON creator_keys(uid);

CREATE TABLE IF NOT EXISTS holds (
 fingerprint TEXT PRIMARY KEY, owner_only INTEGER NOT NULL
);
