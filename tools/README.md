# Verification tools
Run python3 tools/verify_demo.py after the initial synthetic ten-file scenario reaches terminal status and the dashboard refreshes. It verifies source digests, persisted outcomes, output ownership and the dashboard's displayed counters. It is read-only and intentionally fails if you added further inputs. Python 3.8+ is optional; the .NET build and tests only need Docker.
