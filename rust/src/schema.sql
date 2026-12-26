CREATE TABLE meta (
	name TEXT PRIMARY KEY NOT NULL,
	value TEXT
);
CREATE TABLE server (
	guid TEXT PRIMARY KEY NOT NULL,
	name TEXT,
	enabled INTEGER NOT NULL,
	enabled_time INTEGER NOT NULL,
	connected_time INTEGER NOT NULL,
	port INTEGER NOT NULL
);
CREATE TABLE channel (
	guid TEXT PRIMARY KEY NOT NULL,
	server_guid TEXT NOT NULL REFERENCES server (guid) ON DELETE CASCADE,
	name TEXT,
	enabled INTEGER NOT NULL,
	enabled_time INTEGER NOT NULL,
	connected_time INTEGER NOT NULL,
	topic TEXT,
	user_count INTEGER NOT NULL,
	ask_for_version INTEGER NOT NULL,
	message_after_connect TEXT
);
CREATE INDEX channel_server ON channel (server_guid);
CREATE TABLE bot (
	guid TEXT PRIMARY KEY NOT NULL,
	channel_guid TEXT NOT NULL REFERENCES channel (guid) ON DELETE CASCADE,
	name TEXT,
	enabled INTEGER NOT NULL,
	enabled_time INTEGER NOT NULL,
	connected_time INTEGER NOT NULL,
	last_message TEXT,
	last_message_time INTEGER NOT NULL,
	last_contact INTEGER NOT NULL,
	info_speed_max INTEGER NOT NULL,
	info_speed_current INTEGER NOT NULL,
	info_slot_total INTEGER NOT NULL,
	info_slot_current INTEGER NOT NULL,
	info_queue_total INTEGER NOT NULL,
	info_queue_current INTEGER NOT NULL,
	passive_dcc_time INTEGER NOT NULL
);
CREATE INDEX bot_channel ON bot (channel_guid);
CREATE TABLE packet (
	guid TEXT PRIMARY KEY NOT NULL,
	bot_guid TEXT NOT NULL REFERENCES bot (guid) ON DELETE CASCADE,
	name TEXT,
	enabled INTEGER NOT NULL,
	enabled_time INTEGER NOT NULL,
	connected_time INTEGER NOT NULL,
	id INTEGER NOT NULL,
	size INTEGER NOT NULL,
	real_size INTEGER NOT NULL,
	real_name TEXT,
	last_updated INTEGER NOT NULL,
	last_mentioned INTEGER NOT NULL
);
CREATE INDEX packet_bot ON packet (bot_guid);
CREATE TABLE file (
	guid TEXT PRIMARY KEY NOT NULL,
	name TEXT,
	enabled INTEGER NOT NULL,
	enabled_time INTEGER NOT NULL,
	connected_time INTEGER NOT NULL,
	tmp_name TEXT,
	size INTEGER NOT NULL,
	current_size INTEGER NOT NULL
);
CREATE TABLE search (
	guid TEXT PRIMARY KEY NOT NULL,
	name TEXT,
	enabled INTEGER NOT NULL,
	enabled_time INTEGER NOT NULL,
	connected_time INTEGER NOT NULL,
	size INTEGER NOT NULL
);
CREATE TABLE api_key (
	guid TEXT PRIMARY KEY NOT NULL,
	name TEXT,
	enabled INTEGER NOT NULL,
	enabled_time INTEGER NOT NULL,
	connected_time INTEGER NOT NULL,
	error_count INTEGER NOT NULL,
	success_count INTEGER NOT NULL
);
CREATE TABLE snapshot (
	id INTEGER PRIMARY KEY,
	time INTEGER NOT NULL,
	bytes_received INTEGER NOT NULL,
	bots_online INTEGER NOT NULL,
	packets INTEGER NOT NULL
);
CREATE INDEX snapshot_time ON snapshot (time);
CREATE TABLE snapshot_server (
	id INTEGER PRIMARY KEY,
	server_guid TEXT NOT NULL UNIQUE,
	name TEXT
);
CREATE TABLE snapshot_network (
	snapshot_id INTEGER NOT NULL REFERENCES snapshot (id) ON DELETE CASCADE,
	server INTEGER NOT NULL REFERENCES snapshot_server (id),
	connected INTEGER NOT NULL,
	PRIMARY KEY (snapshot_id, server)
) WITHOUT ROWID;
CREATE TABLE download (
	id INTEGER PRIMARY KEY,
	nzo_id TEXT,
	name TEXT,
	manual INTEGER NOT NULL,
	client TEXT,
	category TEXT,
	bot TEXT,
	network TEXT,
	size INTEGER NOT NULL,
	started INTEGER,
	finished INTEGER NOT NULL,
	completed INTEGER NOT NULL,
	message TEXT,
	path TEXT
);
CREATE INDEX download_finished ON download (finished);
