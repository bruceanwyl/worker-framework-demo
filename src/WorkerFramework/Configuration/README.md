# Worker configuration
JSON selects a registered implementation (not arbitrary executable type names), a unique worker name, five disjoint paths under one local data root, mask, polling and retry delay. All workers must use independent directories on the same filesystem. The trusted developer controls configuration. No credentials or absolute workstation paths are included.
