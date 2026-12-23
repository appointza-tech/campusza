-- Hot-path composite indexes for homework, enrollments, exams, replacements, and notices.
-- Idempotent: every index uses IF NOT EXISTS, and each statement is isolated so a missing
-- table or column on an older database only raises a NOTICE instead of aborting the script.
-- Existing indexes from add_scale_indexes.sql, 20261207_qa_r8_comprehensive_fixes.sql,
-- 20261211_add_launch_performance_indexes.sql, create_exam_module.sql, and
-- add_exam_phase5_indexes.sql are left in place. This file only adds lookups those
-- migrations did not already cover.
-- The app works the same before and after this runs; it only makes queries faster.
-- Tip: on a busy production database you can run each CREATE INDEX with CONCURRENTLY by hand instead.

DO $$ BEGIN
    CREATE INDEX IF NOT EXISTS idx_homework_org_class_assigned
        ON homework_assignments (organization_id, class_id, assigned_date)
        WHERE is_active = true;
EXCEPTION WHEN undefined_table OR undefined_column OR invalid_parameter_value THEN
    RAISE NOTICE 'skipped idx_homework_org_class_assigned: %', SQLERRM;
END $$;

DO $$ BEGIN
    CREATE INDEX IF NOT EXISTS idx_homework_org_staff_assigned
        ON homework_assignments (organization_id, staff_id, assigned_date)
        WHERE is_active = true;
EXCEPTION WHEN undefined_table OR undefined_column OR invalid_parameter_value THEN
    RAISE NOTICE 'skipped idx_homework_org_staff_assigned: %', SQLERRM;
END $$;

DO $$ BEGIN
    CREATE INDEX IF NOT EXISTS idx_enrollments_org_class_current
        ON student_enrollments (organization_id, class_id, is_current)
        WHERE is_current = true AND is_active = true;
EXCEPTION WHEN undefined_table OR undefined_column OR invalid_parameter_value THEN
    RAISE NOTICE 'skipped idx_enrollments_org_class_current: %', SQLERRM;
END $$;

DO $$ BEGIN
    CREATE INDEX IF NOT EXISTS idx_exam_sessions_org_series_status
        ON exam_sessions (organization_id, exam_series_id, status);
EXCEPTION WHEN undefined_table OR undefined_column OR invalid_parameter_value THEN
    RAISE NOTICE 'skipped idx_exam_sessions_org_series_status: %', SQLERRM;
END $$;

DO $$ BEGIN
    CREATE INDEX IF NOT EXISTS idx_exam_marks_org_session_enrollment
        ON exam_marks (organization_id, exam_session_id, student_enrollment_id);
EXCEPTION WHEN undefined_table OR undefined_column OR invalid_parameter_value THEN
    RAISE NOTICE 'skipped idx_exam_marks_org_session_enrollment: %', SQLERRM;
END $$;

DO $$ BEGIN
    CREATE INDEX IF NOT EXISTS idx_exam_result_pub_org_series_status
        ON exam_result_publications (organization_id, exam_series_id, status);
EXCEPTION WHEN undefined_table OR undefined_column OR invalid_parameter_value THEN
    RAISE NOTICE 'skipped idx_exam_result_pub_org_series_status: %', SQLERRM;
END $$;

DO $$ BEGIN
    CREATE INDEX IF NOT EXISTS idx_staff_replacements_org_date_status
        ON staff_replacements (organization_id, date, status)
        WHERE is_active = true;
EXCEPTION WHEN undefined_table OR undefined_column OR invalid_parameter_value THEN
    RAISE NOTICE 'skipped idx_staff_replacements_org_date_status: %', SQLERRM;
END $$;

DO $$ BEGIN
    CREATE INDEX IF NOT EXISTS idx_school_notices_org_audience_active
        ON school_notices (organization_id, audience, is_active, publish_from);
EXCEPTION WHEN undefined_table OR undefined_column OR invalid_parameter_value THEN
    RAISE NOTICE 'skipped idx_school_notices_org_audience_active: %', SQLERRM;
END $$;

DO $$ BEGIN
    CREATE INDEX IF NOT EXISTS idx_users_id_active_status
        ON users (id, is_active, status);
EXCEPTION WHEN undefined_table OR undefined_column OR invalid_parameter_value THEN
    RAISE NOTICE 'skipped idx_users_id_active_status: %', SQLERRM;
END $$;

DO $$ BEGIN
    CREATE INDEX IF NOT EXISTS idx_attendance_org_class_date_active
        ON attendance (organization_id, class_id, date)
        WHERE isactive = true;
EXCEPTION WHEN undefined_table OR undefined_column OR invalid_parameter_value THEN
    RAISE NOTICE 'skipped idx_attendance_org_class_date_active: %', SQLERRM;
END $$;
