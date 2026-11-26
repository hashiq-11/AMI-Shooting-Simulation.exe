-- AMI 3D Shooting Simulation - MySQL Schema
-- Note: Trajectory and replay data remain strictly local to the Unity application
-- and are intentionally excluded from MySQL tables.

CREATE DATABASE IF NOT EXISTS ami_shooting_sim
  CHARACTER SET utf8mb4
  COLLATE utf8mb4_unicode_ci;

USE ami_shooting_sim;

CREATE TABLE IF NOT EXISTS shooting_sessions (
    session_id       VARCHAR(32)  NOT NULL PRIMARY KEY,
    shooter_name     VARCHAR(64)  NOT NULL,
    scenario_name    VARCHAR(128) NOT NULL,
    target_name      VARCHAR(128) NOT NULL,
    started_at_utc   DATETIME(3)  NOT NULL,
    ended_at_utc     DATETIME(3)  NOT NULL,
    duration_seconds FLOAT        NOT NULL,
    end_reason       VARCHAR(32)  NOT NULL,
    total_score      INT          NOT NULL,
    shot_count       INT          NOT NULL,
    created_at       TIMESTAMP    NOT NULL DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE IF NOT EXISTS session_shots (
    shot_id            VARCHAR(48) NOT NULL PRIMARY KEY,
    session_id         VARCHAR(32) NOT NULL,
    shot_order         INT         NOT NULL,
    shot_timestamp_utc DATETIME(3) NOT NULL,
    elapsed_seconds    FLOAT       NOT NULL,
    is_hit             TINYINT(1)  NOT NULL,
    zone_name          VARCHAR(64) NOT NULL,
    points             INT         NOT NULL,
    INDEX idx_session_order (session_id, shot_order),
    CONSTRAINT fk_session_shots_session
        FOREIGN KEY (session_id) REFERENCES shooting_sessions(session_id)
        ON DELETE CASCADE
);
