# A SARIF file without the results in build output. A result without a place in a file stays.
.runs[].results |= map(select(
  (.locations[0].physicalLocation.artifactLocation.uri // "")
  | test("(^|/)(obj|bin)/")
  | not))
