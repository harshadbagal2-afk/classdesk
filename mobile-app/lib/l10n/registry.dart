// All Hindi/Marathi translations, merged from one file per app area.
// To add an area: create strings_<area>.dart with `hi<Area>` / `mr<Area>` maps and list it here.
import 'strings_admin.dart';
import 'strings_common.dart';
import 'strings_exams_results.dart';
import 'strings_live.dart';
import 'strings_materials.dart';
import 'strings_parent.dart';
import 'strings_shared.dart';
import 'strings_student.dart';
import 'strings_teacher.dart';

final Map<String, String> hiStrings = {
  ...hiCommon,
  ...hiShared,
  ...hiAdmin,
  ...hiStudent,
  ...hiExamsResults,
  ...hiTeacher,
  ...hiParent,
  ...hiMaterials,
  ...hiLive,
};

final Map<String, String> mrStrings = {
  ...mrCommon,
  ...mrShared,
  ...mrAdmin,
  ...mrStudent,
  ...mrExamsResults,
  ...mrTeacher,
  ...mrParent,
  ...mrMaterials,
  ...mrLive,
};
