import sqlite3
import tempfile
import unittest
from pathlib import Path

from export_sqlite import export, literal


class ExportTests(unittest.TestCase):
    def test_snowflake_and_text(self):
        self.assertEqual(literal("GuildId", -1), str(2**64 - 1))
        self.assertEqual(literal("RequiredRoleId", None), "NULL")
        self.assertEqual(literal("Emoji", "👍"), "convert_from(decode('f09f918d', 'hex'), 'UTF8')")
        self.assertEqual(literal("DeniedReason", "x'\n"), "convert_from(decode('78270a', 'hex'), 'UTF8')")

    def test_export_legacy_schema(self):
        with tempfile.TemporaryDirectory() as directory:
            db = Path(directory) / "legacy.db"
            out = Path(directory) / "import.sql"
            with sqlite3.connect(db) as connection:
                connection.executescript("""
                CREATE TABLE Lobbies (GuildId INTEGER PRIMARY KEY, ChannelId INTEGER);
                CREATE TABLE TemporaryRooms (ChannelId INTEGER PRIMARY KEY, GuildId INTEGER, OwnerId INTEGER);
                CREATE TABLE RoleSelectors (Id INTEGER PRIMARY KEY, GuildId INTEGER, MessageId INTEGER,
                    ChannelId INTEGER, RoleId INTEGER, Emoji TEXT);
                INSERT INTO Lobbies VALUES(1,2);
                INSERT INTO TemporaryRooms VALUES(3,1,5);
                INSERT INTO RoleSelectors VALUES(7,1,8,2,9,'test');
                """)
            connection.close()
            self.assertEqual(export(db, out), 3)
            contents = out.read_text(encoding="utf-8")
            self.assertIn('VALUES (7, 1, 8, 2, 9,', contents)
            self.assertIn(", NULL, NULL);", contents)
            self.assertIn("setval", contents)
            with self.assertRaises(FileExistsError):
                export(db, out)


if __name__ == "__main__":
    unittest.main()
