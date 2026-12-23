// Made by tools/legal_texts.mjs from LoneWolfArena/legal/: do not edit (run it again after changing a file there).
// name: {title, the line under it, [[heading, [line, ...]], ...]}
export const LEGAL = Object.freeze({
  privacy: {
    title: "PRIVACY NOTICE",
    note: "23 December 2026. New: how long we keep things.",
    parts: [
      ["WHO WE ARE", [
        "One private person in India makes and runs Wolf Arena (\"we\").",
        "You play under a random player ID. We never ask for your real name, a password, e-mail or phone number.",
        "No ads, no tracking, no selling of your data. The game does not read your location, contacts or camera.",
      ]],
      ["ON YOUR PHONE", [
        "Profile, settings, last 20 matches, last coin orders, friends, blocked and recent players, waiting crash reports, a recovery code not saved yet, the secret key behind your player ID.",
        "Your last 50 messages with each friend, for 24 hours.",
        "Not in phone backups.",
      ]],
      ["ON OUR SERVERS", [
        "Hosting companies (today Cloudflare) run them for us.",
        "Account (player ID, name, public key, game version, first and last visit): for online play. No end date.",
        "Player card, friend requests, your public room: so others find you. 7 days at most after your last visit.",
        "Locked copy of your progress, with a code made from your phone's device number: for a reinstall. Only this phone opens it. Until DELETE MY DATA.",
        "Match results, fair-play score, bans: for fair matches. No end date.",
        "Crash reports (phone model, memory, graphics, Android version, log lines; no name, no player ID): to repair the game. 30 days. Settings, ONLINE turns them off.",
        "Internet (IP) address: to stop abuse. Kept only as a scrambled code, 2 days.",
        "Weekly safety copy: in case a server breaks. 8 weeks; coin history: no end date.",
      ]],
      ["WHAT OTHER PLAYERS SEE", [
        "Everyone online can see your player card (name, player ID, outfit, pictures, signature, level, last visit), whether you are in a match, your public room (name, rules, host), and your career unless you turn SHOW MY CAREER off.",
        "So do not use your real name.",
      ]],
      ["MATCHES AND FAIR PLAY", [
        "Our match server plays every online match: it gets your name, player ID, outfit and moves, not your chat.",
        "A match search sends the player IDs of your group, players you blocked and, if only friends may challenge you, your friends: for that search only.",
        "The server bans cheating by itself: 1 day, then 7 days, then for good.",
      ]],
      ["CHAT, VOICE AND REPORTS", [
        "Chat and voice are end-to-end encrypted: only the players they are for can read or hear them, we cannot. In a match that is your team; in a team match of only your group, both teams.",
        "The microphone is off until you turn MIC on. Voice is never recorded.",
        "Your last message to an offline friend waits about a day on our server.",
        "REPORT sends us the player, where it happened, the reason, your words and, from a chat, their last 5 lines. We keep it 90 days and never tell them who sent it.",
      ]],
      ["COINS AND PAYMENTS", [
        "We keep your coin history, orders, paid rooms and withdrawals (with the UPI ID you type). No end date.",
        "You pay in your own UPI app. TranzUPI, the payment company, never gets your player ID; the game never sees your bank details.",
      ]],
      ["YOUR RIGHTS", [
        "See: your profile, HISTORY, TRANSACTIONS, MY REPORTS.",
        "Correct: your name and card, in your profile.",
        "Delete: DELETE MY DATA (Settings, ACCOUNT) clears this phone and, on our servers, your card, waiting messages and the copy of your progress. Use it before you give your phone away. Your account, coins, payments, match results, bans and reports stay, for payments and fair play.",
        "Ask or complain: write to the person who gave you this test version with your player ID.",
        "Under 18? Read this with your parents. Buying coins, paid rooms and withdrawing are for adults only.",
      ]],
    ],
  },
  terms: {
    title: "TERMS OF USE",
    note: "Wolf Arena, 23 December 2026. By playing you accept these terms.",
    parts: [
      ["PLAY FAIR", [
        "No cheats, no changed game files, no tools that give you an edge. A match you tampered with does not count for you. The server bans cheating by itself: 1 day, then 7 days, then for good.",
      ]],
      ["NAMES, CHAT AND VOICE", [
        "Do not insult, threaten or pretend to be someone else. No spam. We can ban a player for it.",
      ]],
      ["ONLINE PLAY", [
        "It goes through our servers: it can be slow, stop, or drop a match. TRAINING works without them.",
      ]],
      ["COINS AND DIAMONDS", [
        "Playing is free. Only PAID CUSTOM rooms ask an entry fee.",
        "COINS pay that fee; you buy them with UPI. Our server holds the fee (coins first, then diamonds); the prize is paid in DIAMONDS.",
        "If the match does not start or has no winner, every fee comes back. If you leave, do not come or cheat, you can lose yours.",
        "Coins and diamonds cannot be sold, traded or passed to another player. We can correct a balance after a fault or abuse.",
      ]],
      ["WITHDRAWING", [
        "Only diamonds can be withdrawn (1 diamond = Rs 1), and only after you have bought coins. We check each request and pay it by hand to your UPI ID. If we refuse it, the diamonds come back, with the reason.",
      ]],
      ["ADULTS ONLY", [
        "Buying coins, PAID CUSTOM rooms and withdrawing are for adults (18+).",
      ]],
      ["YOUR PROGRESS", [
        "It is on your phone. On Android 8 or newer our server keeps a locked copy too, so a reinstall on the same phone within 60 days brings it back, under a new player ID.",
        "Coins and diamonds are on our server. Only your recovery code (COINS, ACCOUNT) moves them to a new player ID: keep it safe and secret.",
      ]],
      ["AS IS", [
        "The game comes as it is, without any warranty: it can have faults or be unavailable.",
      ]],
      ["CHANGES", [
        "These terms can change with a game update. The version in your game applies.",
      ]],
    ],
  },
});
