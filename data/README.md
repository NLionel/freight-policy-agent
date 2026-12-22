# Sample data

Everything in this folder is **fictitious**. "Contoso Freight" is a made-up LTL carrier; fees, rules, limits, shipments and PRO numbers were invented for this demo and do not describe any real carrier or tariff. Concepts such as NMFC freight classes, accessorials and hazmat classes follow common US LTL practice, simplified.

- `policies/`: carrier policies in Markdown. They are the knowledge base for retrieval (RAG). Each document has a `Policy ID` and `##` sections, which become the unit of citation.
- `tms/rates.json`: rate table used by the quote tool.
- `tms/shipments.json`: shipments used by the tracking tool.

Prices appear both in `rates.json` and in the policies on purpose: the agent may answer from either source, so the tests check that they agree.
