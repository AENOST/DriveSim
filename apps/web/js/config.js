/* Deployment settings. Both values are PUBLIC by design: the anon key only identifies the Supabase project;
 * row level security in the database decides what any user may read or write. Never put a service_role key,
 * a password or any other secret here (CI runs gitleaks).
 * Leave both empty to run without accounts: the app then keeps progress in this browser only. */
window.DS_CONFIG = {
  supabaseUrl: 'https://nljydgrzdnpxdzyxjfql.supabase.co',
  supabaseAnonKey: 'sb_publishable_FqllKG4EQ6pTQSsBhINvMw_EI_onqzq'   // publishable key, safe to expose
};
