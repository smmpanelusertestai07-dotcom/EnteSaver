#!/usr/bin/env node
// Makes an admin user of the panel (wa-admin), or sets a new password for one: prints ONE SQL
// statement (the name, a fresh salt and the PBKDF2 hash; never the password) for the integrator to
// run against the game's database. There is no default user and no built-in password anywhere.
//
//   The name and the password come from the environment or from stdin, never from the command line
//   (a command line is kept in the shell history and shown to every user of the machine):
//     WA_ADMIN_NAME      3 to 32 of a-z 0-9 _ . - (typed in any case, kept lowercase)
//     WA_ADMIN_PASSWORD  at least 12 characters, not one character or a short pattern again and
//                        again, not the name
//   What the environment does not give is asked on the terminal (the password twice, nothing shown
//   while it is typed), or read from a pipe: the name on the first line (when not in the
//   environment), then the password.
//
//   cd LoneWolfArena/server
//   node admin/tools/make_admin.mjs > admin_user.sql
//   npx wrangler d1 execute wolf-arena --remote --file admin_user.sql
//   rm admin_user.sql
//
// The same name again replaces that user's password (a forgotten one): every session made before
// it ends at once (session.js). The hash uses admin/src/password.js, as the login does.
import { NAME_RE, makeHash, passwordProblem } from '../src/password.js';

function fail(msg) {
  process.stderr.write(`make_admin: ${msg}\n`);
  process.exit(1);
}

// A line typed on the terminal; hidden: nothing is shown while it is typed.
function ask(prompt, hidden) {
  return new Promise((resolve) => {
    const input = process.stdin;
    process.stderr.write(prompt);
    input.setRawMode(true);
    input.setEncoding('utf8');
    input.resume();
    let text = '';
    const done = (value) => {
      input.setRawMode(false);
      input.pause();
      input.removeListener('data', onData);
      process.stderr.write('\n');
      resolve(value);
    };
    const onData = (chunk) => {
      for (const c of chunk) {
        if (c === '\r' || c === '\n') return done(text);
        if (c === '\u0003' || c === '\u0004') {
          // Ctrl-C / Ctrl-D: stop, print nothing
          input.setRawMode(false);
          process.stderr.write('\n');
          process.exit(130);
        }
        if (c === '\u007f' || c === '\b') {
          const chars = [...text];
          if (chars.length) {
            chars.pop();
            text = chars.join('');
            if (!hidden) process.stderr.write('\b \b');
          }
          continue;
        }
        if (c < ' ') continue;
        text += c;
        if (!hidden) process.stderr.write(c);
      }
      return undefined;
    };
    input.on('data', onData);
  });
}

async function piped() {
  let all = '';
  process.stdin.setEncoding('utf8');
  for await (const chunk of process.stdin) all += chunk;
  return all.split(/\r?\n/);
}

async function main() {
  if (process.argv.length > 2) fail('give the name and the password in WA_ADMIN_NAME / WA_ADMIN_PASSWORD or on stdin, never on the command line.');
  let name = process.env.WA_ADMIN_NAME;
  let password = process.env.WA_ADMIN_PASSWORD;
  if (name === undefined || password === undefined) {
    if (process.stdin.isTTY) {
      if (name === undefined) name = await ask('Admin name: ', false);
      if (password === undefined) {
        password = await ask('Password (at least 12 characters, not shown): ', true);
        if ((await ask('The same password again: ', true)) !== password) fail('the two passwords are not the same.');
      }
    } else {
      const lines = await piped();
      if (name === undefined) name = lines.shift() ?? '';
      if (password === undefined) password = lines.shift() ?? '';
    }
  }
  name = String(name).trim().toLowerCase();
  if (!NAME_RE.test(name)) fail('the name: 3 to 32 of a-z 0-9 _ . - (starting with a letter or a digit).');
  const problem = passwordProblem(password, name);
  if (problem) fail(`the password: ${problem}`);
  const h = await makeHash(password);
  const now = Date.now();
  // name, salt and hash are checked shapes (a-z 0-9 _ . -, hex): nothing in them can end the quotes
  process.stdout.write(
    `INSERT INTO admin_users (name, salt, hash, iter, created, changed) VALUES ('${name}', '${h.salt}', '${h.hash}', ${h.iter}, ${now}, ${now}) ` +
      'ON CONFLICT (name) DO UPDATE SET salt = excluded.salt, hash = excluded.hash, iter = excluded.iter, changed = excluded.changed;\n',
  );
  process.stderr.write(
    `make_admin: the statement for "${name}" is on stdout (a salt and a hash, not the password). Run it with\n` +
      '  npx wrangler d1 execute wolf-arena --remote --file <the file>\n' +
      'then delete the file. The same name again sets a new password and ends that admin\'s sessions.\n',
  );
}

await main();
