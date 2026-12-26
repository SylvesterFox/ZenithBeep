"""Export the legacy ZenithBeep SQLite DB to an INSERT-only PostgreSQL script.

Run on a backup with the bot stopped. Does not modify SQLite or connect to PostgreSQL.
The destination tables must be empty and created by the PostgreSQL migration first.
"""
import argparse
import sqlite3
from pathlib import Path


TABLES = {
    "Lobbies": ("GuildId", "ChannelId"),
    "TemporaryRooms": ("ChannelId", "GuildId", "OwnerId"),
    "RoleSelectors": ("Id", "GuildId", "MessageId", "ChannelId", "RoleId", "Emoji", "RequiredRoleId", "DeniedReason"),
}
OPTIONAL = {"RequiredRoleId", "DeniedReason"}


def literal(column, value):
    if value is None:
        return "NULL"
    if column.endswith("Id") and column != "Id":
        number = int(value)
        if number < 0:
            number += 1 << 64
        if not 0 <= number < 1 << 64:
            raise ValueError(f"Invalid Discord ID: {number}")
        return str(number)
    if column == "Id":
        return str(int(value))
    # Hex encoding avoids SQL escaping issues for Unicode and arbitrary text.
    return f"convert_from(decode('{str(value).encode('utf-8').hex()}', 'hex'), 'UTF8')"


def export(source, output):
    database = sqlite3.connect(Path(source).resolve().as_uri() + "?mode=ro", uri=True)
    try:
        rows = []
        database.execute("BEGIN")
        for table, columns in TABLES.items():
            available = {row[1] for row in database.execute(f'PRAGMA table_info("{table}")')}
            if not available or any(column not in available and column not in OPTIONAL for column in columns):
                raise ValueError(f"Unexpected SQLite schema in {table}")
            selection = ", ".join(f'"{c}"' if c in available else "NULL" for c in columns)
            names = ", ".join(f'"{c}"' for c in columns)
            for record in database.execute(f'SELECT {selection} FROM "{table}"'):
                values = ", ".join(literal(c, value) for c, value in zip(columns, record))
                rows.append(f'INSERT INTO "{table}" ({names}) VALUES ({values});')
        database.rollback()
    finally:
        database.close()
    guard = """BEGIN;
LOCK TABLE "Lobbies", "TemporaryRooms", "RoleSelectors" IN ACCESS EXCLUSIVE MODE;
DO $$ BEGIN
    IF EXISTS (SELECT 1 FROM "Lobbies") OR EXISTS (SELECT 1 FROM "TemporaryRooms")
        OR EXISTS (SELECT 1 FROM "RoleSelectors") THEN
        RAISE EXCEPTION 'Destination legacy tables must be empty';
    END IF;
END $$;
"""
    sequence = """SELECT setval(pg_get_serial_sequence('"RoleSelectors"', 'Id'),
    COALESCE(MAX("Id"), 1), COUNT(*) > 0) FROM "RoleSelectors";
COMMIT;
"""
    content = guard + "\n".join(rows) + "\n" + sequence
    with Path(output).open("x", encoding="utf-8", newline="\n") as file:
        file.write(content)
    return len(rows)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", help="Path to backed-up zenithbeep.db")
    parser.add_argument("output", help="New .sql file (must not already exist)")
    args = parser.parse_args()
    print(f"Exported {export(args.source, args.output)} rows into {args.output}")
