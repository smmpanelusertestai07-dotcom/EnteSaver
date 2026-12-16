extends RefCounted
## Unit tests of the certificate authorities the game trusts for its secure connections (the
## server's https, the relay's wss), run from tests/run_tests.gd: only its own list,
## res://certs/ca-bundle.crt (project setting network/tls/certificate_bundle_override), in place of
## the device's CA store. Checked: the setting; the file (Godot 4.7.2's Mozilla list as the engine
## ships it, byte for byte, every certificate in it readable); every Android export preset packing
## it; its licence line (Licences); and TLS on this machine's loopback, nothing beyond 127.0.0.1: a
## server with a certificate made here is trusted by a client given the list plus that certificate,
## and refused by one given the list alone and by the default (this run is a game run: Godot made
## the list its default at start). The refused handshakes log the engine's "TLS handshake error"
## lines.

const BUNDLE := "res://certs/ca-bundle.crt"
## The SHA-256 of thirdparty/certs/ca-bundle.crt at Godot's 4.7.2-stable tag: a newer list comes
## whole from a newer engine's tag, with this hash and Licences' line changed with it.
const BUNDLE_SHA256 := "33a22c7286f7752131636a11fb9feb3fb12ecd02f1a9b3e54e5901349d37362e"
const BEGIN := "-----BEGIN CERTIFICATE-----"
const END := "-----END CERTIFICATE-----"
const WAIT_MS := 5000


static func run(t: Node) -> void:
	_setting(t)
	_file(t)
	_export(t)
	_licence(t)
	_handshakes(t)


static func _setting(t: Node) -> void:
	t._check(String(ProjectSettings.get_setting("network/tls/certificate_bundle_override", "")) == BUNDLE,
		"tls: the game trusts its own CA list (network/tls/certificate_bundle_override), not the device's store")


static func _file(t: Node) -> void:
	t._check(FileAccess.file_exists(BUNDLE) and FileAccess.get_sha256(BUNDLE) == BUNDLE_SHA256,
		"tls: certs/ca-bundle.crt is Godot 4.7.2's Mozilla list, unchanged (%s)" % FileAccess.get_sha256(BUNDLE))
	var text := FileAccess.get_file_as_string(BUNDLE)
	var all := X509Certificate.new()
	t._check(all.load(BUNDLE) == OK, "tls: the list loads as the engine loads it")
	var blocks := text.split(BEGIN, false)
	var read := 0
	for i in range(1, blocks.size()):
		var one := X509Certificate.new()
		if one.load_from_string(BEGIN + blocks[i].get_slice(END, 0) + END + "\n") == OK:
			read += 1
	t._check(blocks.size() - 1 == 144 and read == 144, "tls: every certificate in the list is readable (%d of %d)" % [read, blocks.size() - 1])


## Each Android preset packs the list: a file of the project is in an export when a pattern of the
## include filter matches it and none of the exclude filter does, with or without res:// (Godot's
## EditorExportPlatform._edit_files_with_filter). (.crt is a resource type too, which "all
## resources" packs; the include filter names it so that no change there can leave it out.)
static func _export(t: Node) -> void:
	var presets := ConfigFile.new()
	var read := presets.load("res://export_presets.cfg") == OK
	var android: Array[String] = []
	var packed: Array[String] = []
	for sec: String in presets.get_sections():
		if sec.begins_with("preset.") and not sec.ends_with(".options") and presets.get_value(sec, "platform", "") == "Android":
			var preset := String(presets.get_value(sec, "name", ""))
			android.append(preset)
			if _filtered(BUNDLE, String(presets.get_value(sec, "include_filter", ""))) \
					and not _filtered(BUNDLE, String(presets.get_value(sec, "exclude_filter", ""))):
				packed.append(preset)
	t._check(read and android.size() == 3 and packed == android,
		"tls: every Android export preset packs certs/ca-bundle.crt (%s of %s)" % [packed, android])
	t._check(not _filtered(BUNDLE, "tests/*,tools/*") and _filtered(BUNDLE, "certs/*.crt") and not _filtered("res://certs/x.crt.bak", "certs/*.crt"),
		"tls: the filter test matches as the export does")


static func _filtered(path: String, filter: String) -> bool:
	for f in filter.split(","):
		var pattern := f.strip_edges()
		if pattern != "" and (path.matchn(pattern) or path.trim_prefix("res://").matchn(pattern)):
			return true
	return false


static func _licence(t: Node) -> void:
	var text := Licences.text()
	t._check(text.contains("CA CERTIFICATES - certs/ca-bundle.crt") and text.contains("Mozilla Public License 2.0")
		and Engine.get_license_info().has("MPL-2.0") and text.contains(String(Engine.get_license_info()["MPL-2.0"]).strip_edges().left(200)),
		"tls: the licences name the CA list with the Mozilla Public License 2.0, whose text they carry")


## A server on 127.0.0.1 with a certificate made here (CN=localhost); clients given different lists.
static func _handshakes(t: Node) -> void:
	var crypto := Crypto.new()
	var key := crypto.generate_rsa(2048)
	var cert := crypto.generate_self_signed_certificate(key, "CN=localhost,O=Lone Wolf Arena unit test,C=IN")
	var tmp := "user://tls_unit_cert.crt"
	var saved := cert.save(tmp) == OK
	var pem := FileAccess.get_file_as_string(tmp)
	DirAccess.remove_absolute(ProjectSettings.globalize_path(tmp))
	var bundle := FileAccess.get_file_as_string(BUNDLE)
	var plus := X509Certificate.new()
	var only := X509Certificate.new()
	var made := saved and pem.begins_with(BEGIN) and plus.load_from_string(bundle + "\n" + pem) == OK and only.load_from_string(bundle) == OK
	t._check(made, "tls: a local certificate and the two lists are made")
	if not made:
		return
	var server := TLSOptions.server(key, cert)
	t._check(_handshake(server, TLSOptions.client(plus)) == StreamPeerTLS.STATUS_CONNECTED,
		"tls: a client given the list plus the local certificate connects (the list loads and verifies)")
	t._check(_handshake(server, TLSOptions.client(only)) == StreamPeerTLS.STATUS_ERROR,
		"tls: a client given the list alone refuses the local certificate")
	t._check(_handshake(server, TLSOptions.client()) == StreamPeerTLS.STATUS_ERROR,
		"tls: the default client (the game's https and wss) refuses a certificate its list does not hold")


## One TLS handshake on the loopback, both ends polled here until the client's side is done: the
## client's StreamPeerTLS status then (-1 when it never got to start).
static func _handshake(server_options: TLSOptions, client_options: TLSOptions) -> int:
	var listener := TCPServer.new()
	if listener.listen(0, "127.0.0.1") != OK:
		return -1
	var tcp := StreamPeerTCP.new()
	tcp.connect_to_host("127.0.0.1", listener.get_local_port())
	var client := StreamPeerTLS.new()
	var host := StreamPeerTLS.new()
	var accepted := false
	var started := false
	var end := Time.get_ticks_msec() + WAIT_MS
	while Time.get_ticks_msec() < end:
		tcp.poll()
		if not accepted and listener.is_connection_available():
			accepted = host.accept_stream(listener.take_connection(), server_options) == OK
		if not started and tcp.get_status() == StreamPeerTCP.STATUS_CONNECTED:
			started = client.connect_to_stream(tcp, "localhost", client_options) == OK
		# (the server's side reads as connected once accepted; its polls go on with the handshake)
		if accepted and host.get_status() in [StreamPeerTLS.STATUS_HANDSHAKING, StreamPeerTLS.STATUS_CONNECTED]:
			host.poll()
		if started:
			client.poll()
			if client.get_status() != StreamPeerTLS.STATUS_HANDSHAKING:
				break
		OS.delay_msec(1)
	var out := client.get_status() if started else -1
	client.disconnect_from_stream()
	host.disconnect_from_stream()
	listener.stop()
	return out
