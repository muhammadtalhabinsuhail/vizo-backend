-- ============================================================================
--  52  Stock Correction is not the order department's
-- ============================================================================
--
--  The owner, 1 Dec: "stock correction order depart k pas ni hoga". Takes
--  stock.correct away from the order-dept role. The menu item, the route guard
--  (proxy.ts) and every adjustments endpoint (InventoryController, now
--  perm:stock.correct) go by it; the Super Admin keeps it.
--
--  Permissions travel in the sign-in token: an order-desk user already signed
--  in loses the screen at their next sign-in (the API refuses them at once).
--
--  Rollback:
--    INSERT INTO "RolePermission" ("RoleId", "PermissionId")
--    SELECT r."RoleId", p."PermissionId" FROM "Role" r, "Permission" p
--     WHERE r."RoleKey" = 'order-dept' AND p."PermissionKey" = 'stock.correct';
--
--  Idempotent.
-- ============================================================================

BEGIN;

DELETE FROM "RolePermission"
 WHERE "RoleId" = (SELECT "RoleId" FROM "Role" WHERE "RoleKey" = 'order-dept')
   AND "PermissionId" = (SELECT "PermissionId" FROM "Permission" WHERE "PermissionKey" = 'stock.correct');

COMMIT;
