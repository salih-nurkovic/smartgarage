import 'package:flutter/material.dart';

import '../../core/formatting.dart';
import '../../core/theme.dart';
import '../../core/validators.dart';
import '../booking/slot_picker.dart';

/// When a service done elsewhere took place, and the odometer reading at that time.
typedef DoneRecord = ({DateTime? performedAtUtc, int mileageKm});

/// Asks when the service was done and at what mileage. Both describe the same occasion: the
/// interval to the next service is counted from them. Today keeps the current reading as its
/// suggestion; an earlier day needs the reading the customer had then.
Future<DoneRecord?> askDoneRecord(
  BuildContext context, {
  required String serviceName,
  required int currentMileageKm,
}) =>
    showDialog<DoneRecord>(
      context: context,
      builder: (_) => _MarkDoneDialog(serviceName: serviceName, currentMileageKm: currentMileageKm),
    );

class _MarkDoneDialog extends StatefulWidget {
  const _MarkDoneDialog({required this.serviceName, required this.currentMileageKm});

  final String serviceName;
  final int currentMileageKm;

  @override
  State<_MarkDoneDialog> createState() => _MarkDoneDialogState();
}

class _MarkDoneDialogState extends State<_MarkDoneDialog> {
  static const _yearsBack = 5;

  final _form = GlobalKey<FormState>();
  late final _mileage = TextEditingController(text: widget.currentMileageKm.toString());
  DateTime _date = garageToday();

  bool get _isToday => _date == garageToday();

  @override
  void dispose() {
    _mileage.dispose();
    super.dispose();
  }

  Future<void> _pickDate() async {
    final today = garageToday();
    final picked = await showDatePicker(
      context: context,
      initialDate: _date,
      firstDate: DateTime.utc(today.year - _yearsBack, today.month, today.day),
      lastDate: today,
      helpText: 'Kada je usluga obavljena?',
      cancelText: 'Odustani',
      confirmText: 'Izaberi',
    );
    if (picked == null) {
      return;
    }
    setState(() {
      _date = DateTime.utc(picked.year, picked.month, picked.day);
      // The current reading belongs to today; an earlier day needs the reading from then.
      if (!_isToday && _mileage.text == widget.currentMileageKm.toString()) {
        _mileage.clear();
      }
    });
  }

  String? _validateMileage(String? value) =>
      Validators.mileage(value) ??
      (int.parse(value!.trim()) > widget.currentMileageKm
          ? 'Kilometraža ne može biti veća od trenutne (${widget.currentMileageKm} km).'
          : null);

  @override
  Widget build(BuildContext context) => AlertDialog(
        title: const Text('Usluga je već obavljena?'),
        content: Form(
          key: _form,
          child: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Text('Označite da je "${widget.serviceName}" urađena na ovom vozilu, npr. u drugom servisu. '
                    'Sljedeći servis se računa od ovog datuma i kilometraže.'),
                const SizedBox(height: 16),
                InkWell(
                  borderRadius: BorderRadius.circular(AppTheme.radius),
                  onTap: _pickDate,
                  child: InputDecorator(
                    decoration: const InputDecoration(
                      labelText: 'Datum',
                      suffixIcon: Icon(Icons.calendar_month_outlined),
                    ),
                    child: Text(_isToday ? 'Danas' : Fmt.date(_date)),
                  ),
                ),
                const SizedBox(height: 16),
                TextFormField(
                  controller: _mileage,
                  keyboardType: TextInputType.number,
                  decoration: InputDecoration(
                    labelText: 'Kilometraža tada (km)',
                    helperText: 'Trenutno: ${widget.currentMileageKm} km',
                  ),
                  validator: _validateMileage,
                ),
              ],
            ),
          ),
        ),
        actions: [
          TextButton(onPressed: () => Navigator.of(context).pop(), child: const Text('Odustani')),
          FilledButton(
            style: FilledButton.styleFrom(minimumSize: const Size(110, 44)),
            onPressed: () {
              if (_form.currentState!.validate()) {
                Navigator.of(context).pop((
                  performedAtUtc: _isToday ? null : _date,
                  mileageKm: int.parse(_mileage.text.trim()),
                ));
              }
            },
            child: const Text('Obavljeno'),
          ),
        ],
      );
}
