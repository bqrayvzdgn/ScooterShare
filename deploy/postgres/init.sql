-- Executed by the postgis image on first start (empty data volume).
-- PostGIS adds geometry/geography types, GiST spatial indexes and ST_* functions to PostgreSQL.
CREATE EXTENSION IF NOT EXISTS postgis;

-- The Telemetry service owns a separate database on the same server (ARCHITECTURE.md §3).
CREATE DATABASE telemetry;
\connect telemetry
CREATE EXTENSION IF NOT EXISTS postgis;
