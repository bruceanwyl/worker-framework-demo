# Worker container
The multistage image compiles the WorkerFramework and WorkerDemo projects and publishes a Release-mode runtime. The host binds only the configured local data directory, runs with the requested non-root UID/GID and has no network at runtime. The dashboard is an atomic HTML snapshot in that data directory.
