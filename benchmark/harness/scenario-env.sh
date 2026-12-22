# Sourced by run-search.sh: values some scenarios need from the data.
#
# KEYSET_DEEP_CURSOR — keyset cursor positioned after row 99,980 of the
# caller's tenant in keyset order (created_at DESC, id DESC), so the keyset
# "deep" request returns rows 99,981..100,000: the same depth as the OFFSET
# scenario's page 5000 of 20 (OFFSET 99,980). If the tenant has fewer rows,
# the cursor sits after the last row (both then return an empty page).
CALLER_ID=$(psql -tAc "SELECT id FROM candidates WHERE tenant_id = 1 AND email = 'user@example.com'")
row=$(psql -tA -F: -c "SELECT (extract(epoch FROM created_at) * 10000000)::bigint + 621355968000000000, id
                        FROM candidates WHERE tenant_id = 1 AND id <> $CALLER_ID
                        ORDER BY created_at DESC, id DESC OFFSET 99979 LIMIT 1")
if [[ -z $row ]]; then
  row=$(psql -tA -F: -c "SELECT (extract(epoch FROM created_at) * 10000000)::bigint + 621355968000000000, id
                          FROM candidates WHERE tenant_id = 1 AND id <> $CALLER_ID
                          ORDER BY created_at ASC, id ASC LIMIT 1")
fi
KEYSET_DEEP_CURSOR=$(printf 'v1:%s' "$row" | base64 -w0 | tr '+/' '-_' | tr -d '=')
export KEYSET_DEEP_CURSOR
