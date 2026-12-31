# Demo transformations
Two implementations are configured by name: normalize produces structured item JSON and summarize produces totals. Both use an entirely fictional CSV schema and are deterministic. Only the demo plugin recognizes filenames prefixed retry- (first two attempts fail) or fail- (all fail). This explicit fault injection illustrates recovery and does not exist in the framework.
