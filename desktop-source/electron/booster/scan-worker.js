const { parentPort } = require('node:worker_threads');
const games = require('./games');
const catalog = require('./games-catalog');

async function scan() {
  const { found, programs, steamRoot } = await games.scanAll();
  parentPort.postMessage({
    steamRoot,
    lastPlayed: games.steamLastPlayed(steamRoot),
    installedGames: games.matchCatalog(catalog, found, programs),
  });
}

scan().catch((error) => {
  process.nextTick(() => { throw error; });
});
