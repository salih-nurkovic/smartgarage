import '../../core/formatting.dart';
import 'common.dart';

/// One thing a user did, as the server words it for a feed.
class ActivityItem {
  const ActivityItem({
    required this.atUtc,
    required this.kind,
    required this.actorName,
    required this.text,
    required this.appointmentId,
  });

  factory ActivityItem.fromJson(Json json) => ActivityItem(
    atUtc: parseUtc(json['atUtc'] as String),
    kind: json['kind'] as String,
    actorName: json['actorName'] as String,
    text: json['text'] as String,
    appointmentId: json['appointmentId'] as int?,
  );

  final DateTime atUtc;

  /// Registration, Booking, StatusChange, Payment, Review or Vehicle.
  final String kind;
  final String actorName;
  final String text;
  final int? appointmentId;
}

/// What one customer has and did, for the administrator.
class UserOverview {
  const UserOverview({
    required this.createdAtUtc,
    required this.lastLoginAtUtc,
    required this.vehicleCount,
    required this.appointmentCount,
    required this.activeAppointmentCount,
    required this.completedAppointmentCount,
    required this.paymentCount,
    required this.totalPaid,
    required this.reviewCount,
    required this.recentActivity,
  });

  factory UserOverview.fromJson(dynamic json) {
    final map = json as Json;
    return UserOverview(
      createdAtUtc: parseUtc(map['createdAtUtc'] as String),
      lastLoginAtUtc: parseUtcOrNull(map['lastLoginAtUtc']),
      vehicleCount: map['vehicleCount'] as int,
      appointmentCount: map['appointmentCount'] as int,
      activeAppointmentCount: map['activeAppointmentCount'] as int,
      completedAppointmentCount: map['completedAppointmentCount'] as int,
      paymentCount: map['paymentCount'] as int,
      totalPaid: toDouble(map['totalPaid']),
      reviewCount: map['reviewCount'] as int,
      recentActivity: toList(map['recentActivity'], ActivityItem.fromJson),
    );
  }

  final DateTime createdAtUtc;
  final DateTime? lastLoginAtUtc;
  final int vehicleCount;
  final int appointmentCount;
  final int activeAppointmentCount;
  final int completedAppointmentCount;
  final int paymentCount;
  final double totalPaid;
  final int reviewCount;
  final List<ActivityItem> recentActivity;
}

/// An appointment in a mechanic's list of work.
class AssignedWork {
  const AssignedWork({
    required this.appointmentId,
    required this.number,
    required this.startUtc,
    required this.status,
    required this.customerFullName,
    required this.vehicleDisplay,
  });

  factory AssignedWork.fromJson(Json json) => AssignedWork(
    appointmentId: json['appointmentId'] as int,
    number: json['appointmentNumber'] as String,
    startUtc: parseUtc(json['scheduledStartUtc'] as String),
    status: json['status'] as String,
    customerFullName: json['customerFullName'] as String,
    vehicleDisplay: json['vehicleDisplay'] as String,
  );

  final int appointmentId;
  final String number;
  final DateTime startUtc;
  final String status;
  final String customerFullName;
  final String vehicleDisplay;
}

/// A mechanic's assigned work and recent actions.
class EmployeeOverview {
  const EmployeeOverview({
    required this.lastLoginAtUtc,
    required this.assignedTotal,
    required this.assignedOpen,
    required this.completedJobs,
    required this.upcomingWork,
    required this.recentActivity,
  });

  factory EmployeeOverview.fromJson(dynamic json) {
    final map = json as Json;
    return EmployeeOverview(
      lastLoginAtUtc: parseUtcOrNull(map['lastLoginAtUtc']),
      assignedTotal: map['assignedTotal'] as int,
      assignedOpen: map['assignedOpen'] as int,
      completedJobs: map['completedJobs'] as int,
      upcomingWork: toList(map['upcomingWork'], AssignedWork.fromJson),
      recentActivity: toList(map['recentActivity'], ActivityItem.fromJson),
    );
  }

  final DateTime? lastLoginAtUtc;
  final int assignedTotal;
  final int assignedOpen;
  final int completedJobs;
  final List<AssignedWork> upcomingWork;
  final List<ActivityItem> recentActivity;
}
