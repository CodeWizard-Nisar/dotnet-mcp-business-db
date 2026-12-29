import "@testing-library/jest-dom/vitest";
import { cleanup } from "@testing-library/react";
import { afterEach } from "vitest";

// Each test gets a clean document; a leftover tree from the previous test is the usual cause of
// "found multiple elements" in a suite that passes when run one test at a time.
afterEach(cleanup);
