// THE CRASH DATABASE'S RETENTION (README.txt; ../diag/README.txt RETENTION): what wa-diag keeps past
// its time is deleted by this Worker's cron through its DIAG binding, after the backup. Not built
// yet: the next commits add the deletes.
export async function prune(env) {
  if (!env.DIAG) return { pruned: false, why: 'the D1 binding DIAG is missing' };
  return { pruned: false, why: 'not built yet' };
}
