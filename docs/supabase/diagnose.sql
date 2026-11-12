-- =====================================================================
-- Chromatic Menu - database health check (read-only)
--
-- Use it when the dashboard says "Could not query the database for the
-- schema cache" (PGRST002) or feels slow. It changes nothing.
--
-- Paste it into Supabase > SQL Editor. Run one block at a time: select the
-- block, then click Run. The editor only shows the result of the last
-- statement it ran.
-- =====================================================================


-- ---------------------------------------------------------------------
-- 1. Overview: size, connections, long queries, locks
-- ---------------------------------------------------------------------
select 'database size' as check, pg_size_pretty(pg_database_size(current_database())) as value
union all
select 'heartbeats rows', count(*)::text from public.heartbeats
union all
select 'heartbeats oldest / newest',
       coalesce(min(ts)::text, '-') || '  /  ' || coalesce(max(ts)::text, '-')
from public.heartbeats
union all
select 'heartbeats table + indexes', pg_size_pretty(pg_total_relation_size('public.heartbeats'))
union all
select 'connections in use / allowed',
       (select count(*) from pg_stat_activity)::text || ' / ' || current_setting('max_connections')
union all
select 'queries running longer than 5 s',
       count(*)::text
from pg_stat_activity
where state <> 'idle' and pid <> pg_backend_pid() and now() - query_start > interval '5 seconds'
union all
select 'sessions waiting on a lock',
       count(*)::text
from pg_stat_activity
where cardinality(pg_blocking_pids(pid)) > 0
union all
select 'oldest open transaction',
       coalesce(date_trunc('second', max(now() - xact_start))::text, 'none')
from pg_stat_activity
where xact_start is not null and pid <> pg_backend_pid()
union all
select 'heartbeats dead rows / last autovacuum',
       n_dead_tup::text || '  /  ' || coalesce(last_autovacuum::text, 'never')
from pg_stat_user_tables
where schemaname = 'public' and relname = 'heartbeats';


-- ---------------------------------------------------------------------
-- 2. What is running right now (longest first)
-- ---------------------------------------------------------------------
select pid,
       usename,
       state,
       date_trunc('second', now() - query_start)  as running_for,
       cardinality(pg_blocking_pids(pid))          as blocked_by,
       left(regexp_replace(query, '\s+', ' ', 'g'), 120) as query
from pg_stat_activity
where state <> 'idle' and pid <> pg_backend_pid()
order by query_start;


-- ---------------------------------------------------------------------
-- 3. Scheduled jobs: did the hourly summary and the nightly purge run?
-- ---------------------------------------------------------------------
select j.jobname,
       r.status,
       r.start_time,
       date_trunc('second', r.end_time - r.start_time) as took,
       left(r.return_message, 100)                      as message
from cron.job j
left join lateral (
    select * from cron.job_run_details d
    where d.jobid = j.jobid
    order by d.start_time desc
    limit 3
) r on true
where j.jobname in ('chromatic_daily_summary', 'chromatic_purge_heartbeats')
order by j.jobname, r.start_time desc;


-- ---------------------------------------------------------------------
-- 4. Most expensive queries since the statistics were last reset
-- ---------------------------------------------------------------------
select calls,
       round(total_exec_time::numeric / 1000, 1) as total_seconds,
       round(mean_exec_time::numeric, 1)         as avg_ms,
       left(regexp_replace(query, '\s+', ' ', 'g'), 100) as query
from pg_stat_statements
order by total_exec_time desc
limit 10;
