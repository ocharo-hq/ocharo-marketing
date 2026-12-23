import { InquiryContactMethod, InquiryStatus } from '../../domain/marketing';
import { BooleanField, list, nullable, NumberField, oneOf, shape, StringField } from '../common/MarketingDecoders';

/** @internal The follow-up an enquiry and each recorded change of it carry. */
const FollowUpFields = {
  revision: NumberField,
  status: oneOf(...Object.values(InquiryStatus)),
  note: nullable(StringField),
  assignedTo: nullable(StringField),
  followUpAt: nullable(StringField),
  nextStep: nullable(StringField),
};

const inquiry = shape({
  ...FollowUpFields,
  id: StringField,
  name: StringField,
  contactMethod: oneOf(...Object.values(InquiryContactMethod)),
  contact: StringField,
  message: StringField,
  sourcePath: StringField,
  productId: nullable(StringField),
  isProductUnverified: BooleanField,
  createdAt: StringField,
  updatedAt: nullable(StringField),
});

/** Reads the enquiry answers, with omitted empty values as `null`. */
export const InquiryDecoders = {
  inquiry,
  page: shape({ total: NumberField, offset: NumberField, observedAt: StringField, items: list(inquiry) }),
  activityPage: shape({
    total: NumberField,
    items: list(shape({ ...FollowUpFields, recordedAt: StringField, actor: StringField })),
    nextBeforeRevision: nullable(NumberField),
  }),
} as const;
