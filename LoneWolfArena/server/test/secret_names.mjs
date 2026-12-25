// The names (never a value) that the tests know the Workers' settings by: test/wrangler_secrets.test.mjs
// (no wrangler.toml carries a secret) and test/deploy_list.test.mjs (the deploy list has a line for each).

// Plain settings a [vars] table may hold: switches and public addresses, never a secret.
export const ALLOWED_VARS = new Set([
  'TEST_MODE', 'MAX_ACCOUNTS', 'WITHDRAW_AUTO_RETURN', 'CREDIT_ON_RETURN', 'MATCH_CF_URL',
  'MATCH_NODE_URL', 'DUEL_GUN', 'MATCH_MAPS',
]);

// Every secret the Workers read (README.txt SECRETS, THE KEYS, THE HIDDEN NUMBERS and the rest).
export const SECRET_NAMES = new Set([
  'ADMIN_PATH', 'TOKEN', 'IP_KEY', 'DIAG_IP_KEY', 'TRANZUPI_KEY', 'TRANZUPI_HOOK_TOKEN',
  'PAY_WEBHOOK_SECRET', 'REC_KEY', 'REC_KEY_OLD', 'MATCH_TICKET_KEY', 'MATCH_SERVER_KEY',
  'MATCH_TICKET_KEY_CF', 'MATCH_TICKET_KEY_NODE',
  'MATCH_SERVER_KEY_CF', 'MATCH_SERVER_KEY_NODE', 'REPORT_RULES', 'RELAY_LIMITS', 'DIAG_RULES',
  'AC_RULES', 'ROOM_LIMITS', 'API_LIMITS', 'ADMIN_TOTP_KEY', 'ADMIN_MINT_DAY_MAX', 'COLLUSION_RULES',
  'OK_WORD', 'NUMBERS_KEY', 'CALL_BOT', 'CALL_CHAT', 'CF_ACCOUNT', 'CF_READ',
]);
