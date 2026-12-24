import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { ApiError } from "../../../core/api/http-client.ts";
import {
  ADMIN_DESTINATIONS,
  getAdminPermissionFingerprint,
  getPermittedAdminDestinations,
  hasAdminPermission,
  resolveAdminLandingPath
} from "../admin-navigation.ts";
import { getControlPlaneErrorMessageKey } from "../services/control-plane-api.ts";
import { controlPlaneKeys } from "../hooks/use-control-plane-queries.ts";

describe("Control Plane FE-1 + FE-2 Contracts & Isolation", () => {
  it("filters admin navigation strictly by operator permissions and resolves deterministic landing", () => {
    assert.deepEqual(getPermittedAdminDestinations([]), []);
    assert.equal(resolveAdminLandingPath([]), null);

    const commercialOnly = ["control_plane.customer.read"];
    const commercialNav = getPermittedAdminDestinations(commercialOnly);
    assert.equal(commercialNav.length, 1);
    assert.equal(commercialNav[0]?.path, "/admin/customers");
    assert.equal(resolveAdminLandingPath(commercialOnly), "/admin/customers");

    const fullPerms = ADMIN_DESTINATIONS.map((d) => d.permission);
    assert.equal(getPermittedAdminDestinations(fullPerms).length, 9);
    assert.equal(resolveAdminLandingPath(fullPerms), "/admin");
    assert.equal(hasAdminPermission(commercialOnly, "control_plane.dashboard.read"), false);
  });

  it("isolates Control Plane query keys completely from tenant ERP keys", () => {
    const key = controlPlaneKeys.customers("op-1", getAdminPermissionFingerprint(["control_plane.customer.read"]), {
      page: 1,
      pageSize: 20
    });
    assert.equal(key[0], "control-plane");
    assert.notEqual(key[0], "todir");
    assert.equal(controlPlaneKeys.plans("op-1", "p")[3], "plans");
    assert.equal(controlPlaneKeys.collections("op-1", "p", { page: 1 })[3], "collections");
  });

  it("maps stable Control Plane backend error codes and version conflicts", () => {
    assert.equal(
      getControlPlaneErrorMessageKey(
        new ApiError(409, "Conflict", { code: "control_plane.customer_version_conflict" })
      ),
      "controlPlane:errors.versionConflict"
    );
    assert.equal(
      getControlPlaneErrorMessageKey(
        new ApiError(400, "Bad Request", { code: "control_plane.customer_contact_required" })
      ),
      "controlPlane:errors.contactRequired"
    );
    assert.equal(
      getControlPlaneErrorMessageKey(
        new ApiError(403, "Forbidden", { code: "auth.mfa_step_up_required" })
      ),
      "controlPlane:errors.mfaStepUpRequired"
    );
    assert.equal(
      getControlPlaneErrorMessageKey(
        new ApiError(400, "Bad Request", { code: "control_plane.plan_dependency_missing" })
      ),
      "controlPlane:errors.planDependencyMissing"
    );
    assert.equal(
      getControlPlaneErrorMessageKey(
        new ApiError(400, "Bad Request", { code: "control_plane.limit_not_supported" })
      ),
      "controlPlane:errors.limitNotSupported"
    );
    assert.equal(
      getControlPlaneErrorMessageKey(
        new ApiError(400, "Bad Request", { code: "control_plane.installment_sum_must_match_agreement" })
      ),
      "controlPlane:errors.installmentSumMismatch"
    );
    assert.equal(
      getControlPlaneErrorMessageKey(
        new ApiError(409, "Conflict", { code: "control_plane.subscription_renewal_conflict" })
      ),
      "controlPlane:errors.subscriptionRenewalConflict"
    );
    assert.equal(
      getControlPlaneErrorMessageKey(
        new ApiError(409, "Conflict", { code: "control_plane.customer_provisioning_exists" })
      ),
      "controlPlane:errors.customerProvisioningExists"
    );
    assert.equal(
      getControlPlaneErrorMessageKey(
        new ApiError(409, "Conflict", { code: "control_plane.support_approval_conflict" })
      ),
      "controlPlane:errors.supportApprovalConflict"
    );
    assert.equal(
      getControlPlaneErrorMessageKey(
        new ApiError(409, "Conflict", { code: "control_plane.access_restriction_version_conflict" })
      ),
      "controlPlane:errors.versionConflict"
    );
    assert.equal(
      getControlPlaneErrorMessageKey(
        new ApiError(400, "Bad Request", { code: "export.file_storage_unavailable" })
      ),
      "controlPlane:errors.exportStorageUnavailable"
    );
  });
});
