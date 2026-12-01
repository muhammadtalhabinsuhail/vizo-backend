-- ============================================================================
--  51  The accountant can create orders
-- ============================================================================
--
--  The owner, 1 Dec: "accounts k pas order create ka option ni hai. usko bhi
--  order create ka right do." Grants the accountant role orders.create -- the
--  permission the New Order button, the Ctrl+K "Customer Order" shortcut and
--  POST /sales/orders already go by. An accountant's order is filed under the
--  accountant, as the Super Admin's own orders are, and goes through the same
--  confirm / invoice chain.
--
--  Permissions travel in the sign-in token, so an accountant already signed in
--  sees the button after signing out and in again.
--
--  Rollback:
--    DELETE FROM "RolePermission"
--     WHERE "RoleId" = (SELECT "RoleId" FROM "Role" WHERE "RoleKey" = 'accountant')
--       AND "PermissionId" = (SELECT "PermissionId" FROM "Permission" WHERE "PermissionKey" = 'orders.create');
--
--  Idempotent.
-- ============================================================================

BEGIN;

INSERT INTO "RolePermission" ("RoleId", "PermissionId")
SELECT r."RoleId", p."PermissionId"
  FROM "Role" r, "Permission" p
 WHERE r."RoleKey" = 'accountant' AND p."PermissionKey" = 'orders.create'
   AND NOT EXISTS (SELECT 1 FROM "RolePermission" rp
                    WHERE rp."RoleId" = r."RoleId" AND rp."PermissionId" = p."PermissionId");

COMMIT;
